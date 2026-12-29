using System.IO.Pipes;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using OmniAsset.Agent.Models;

namespace OmniAsset.Agent.Services;

[SupportedOSPlatform("windows")]
public class InactivityLockAgentService
{
    public const string PipeName = "OmniAssetInactivityLockPipe";
    private const string Base32Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly ILogger<InactivityLockAgentService> _logger;
    private readonly IConfiguration _configuration;
    private readonly HttpClient _httpClient;
    private readonly string _stateFilePath;
    private readonly object _stateLock = new();
    private CancellationTokenSource? _pipeCts;

    public InactivityLockAgentService(
        ILogger<InactivityLockAgentService> logger,
        IConfiguration configuration,
        HttpClient? httpClient = null)
    {
        _logger = logger;
        _configuration = configuration;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var dir = Path.Combine(programData, "OmniAsset");
        Directory.CreateDirectory(dir);
        _stateFilePath = Path.Combine(dir, "inactivity_lock.dat");
    }

    public async Task TickAsync(AgentCredentials creds, CancellationToken ct)
    {
        var state = LoadState() ?? new InactivityLockLocalState
        {
            LastSuccessfulSyncUtc = DateTime.UtcNow,
            LastObservedSystemUtc = DateTime.UtcNow,
            MinAcceptedCounter = 1
        };

        var now = DateTime.UtcNow;
        // Clock-rollback protection: only advance LastObservedSystemUtc forward
        if (now >= state.LastObservedSystemUtc.AddMinutes(-2))
        {
            state.LastObservedSystemUtc = now;
        }
        else
        {
            _logger.LogWarning("System clock rollback detected (observed {Observed:O}, current {Current:O}). Keeping strict lock evaluation.",
                state.LastObservedSystemUtc, now);
        }

        // 1. Attempt online sync when HTTPS (or AllowInsecureHttpInDev) permits
        if (IsServerUrlAllowed(creds.ServerUrl))
        {
            await TryFlushPendingEventsAsync(creds, state, ct);
            await TrySyncPolicyFromServerAsync(creds, state, ct);
        }

        // 2. Evaluate lock condition locally
        var evalNow = now >= state.LastObservedSystemUtc ? now : state.LastObservedSystemUtc;
        var shouldLock = EvaluateShouldLock(state, evalNow, out var reason);

        if (shouldLock && !state.IsLocked)
        {
            state.IsLocked = true;
            state.LockReason = reason;
            state.PendingEvents.Add(new PendingLockEvent(true, null, evalNow, reason));
            _logger.LogWarning("Inactivity lock triggered locally: {Reason}", reason);
        }

        SaveState(state);

        if (state.IsLocked)
        {
            EnsurePipeServerRunning(creds.DeviceId);
            var helperPath = Path.Combine(AppContext.BaseDirectory, "OmniAsset.WallpaperHelper.exe");
            SessionLauncher.LaunchInactivityLockOverlayInActiveSessions(
                helperPath,
                Environment.MachineName,
                state.LockReason ?? "Device exceeded maximum offline period.",
                _logger);
        }
    }

    public static bool EvaluateShouldLock(InactivityLockLocalState state, DateTime nowUtc, out string reason)
    {
        reason = string.Empty;
        if (!state.IsEnabled)
            return false;

        if (state.PolicyMode == 1 && state.MaxOfflineMinutes is > 0)
        {
            var elapsed = (nowUtc - state.LastSuccessfulSyncUtc).TotalMinutes;
            if (elapsed >= state.MaxOfflineMinutes.Value)
            {
                reason = $"Device has been offline for {(int)elapsed} minute(s) (limit: {state.MaxOfflineMinutes.Value} minute(s)).";
                return true;
            }
        }
        else if (state.PolicyMode == 2 && state.CutoffAtUtc.HasValue)
        {
            if (nowUtc >= state.CutoffAtUtc.Value && state.LastSuccessfulSyncUtc < state.CutoffAtUtc.Value)
            {
                reason = $"Device missed required check-in cutoff ({state.CutoffAtUtc.Value:yyyy-MM-dd HH:mm} UTC).";
                return true;
            }
        }

        return false;
    }

    public static bool VerifyOfflineUnlockKey(string unlockSecretBase64, Guid deviceId, long minCounter, string candidateKey, out long matchedCounter)
    {
        matchedCounter = 0;
        if (string.IsNullOrWhiteSpace(unlockSecretBase64) || string.IsNullOrWhiteSpace(candidateKey))
            return false;

        var normalized = candidateKey.Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();
        if (normalized.Length != 16)
            return false;

        var secretBytes = Convert.FromBase64String(unlockSecretBase64);
        for (long c = minCounter; c <= minCounter + 25; c++)
        {
            var msg = Encoding.UTF8.GetBytes($"{deviceId:N}:{c}");
            var hmac = HMACSHA256.HashData(secretBytes, msg);
            var expected = EncodeBase32(hmac.AsSpan(0, 10));
            if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(normalized)))
            {
                matchedCounter = c;
                return true;
            }
        }
        return false;
    }

    private static string EncodeBase32(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder(16);
        int buffer = data[0];
        int next = 1;
        int bitsLeft = 8;
        while (sb.Length < 16 && (bitsLeft > 0 || next < data.Length))
        {
            if (bitsLeft < 5)
            {
                if (next < data.Length)
                {
                    buffer <<= 8;
                    buffer |= data[next++] & 0xFF;
                    bitsLeft += 8;
                }
                else
                {
                    int pad = 5 - bitsLeft;
                    buffer <<= pad;
                    bitsLeft += pad;
                }
            }
            int idx = 0x1F & (buffer >> (bitsLeft - 5));
            bitsLeft -= 5;
            sb.Append(Base32Alphabet[idx]);
        }
        return sb.ToString();
    }

    private void EnsurePipeServerRunning(Guid deviceId)
    {
        if (_pipeCts != null && !_pipeCts.IsCancellationRequested)
            return;

        _pipeCts = new CancellationTokenSource();
        var token = _pipeCts.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var ps = new PipeSecurity();
                    ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                        PipeAccessRights.ReadWrite, AccessControlType.Allow));
                    ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                        PipeAccessRights.FullControl, AccessControlType.Allow));

                    using var server = NamedPipeServerStreamAcl.Create(
                        PipeName, PipeDirection.InOut, 4, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous, 1024, 1024, ps);

                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                    using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

                    var candidate = await reader.ReadLineAsync(token);
                    var st = LoadState();
                    if (st != null && !string.IsNullOrWhiteSpace(st.UnlockSecret) &&
                        VerifyOfflineUnlockKey(st.UnlockSecret, deviceId, st.MinAcceptedCounter, candidate ?? string.Empty, out var matched))
                    {
                        st.IsLocked = false;
                        st.LockReason = null;
                        st.MinAcceptedCounter = matched + 1;
                        st.LastSuccessfulSyncUtc = DateTime.UtcNow;
                        st.LastObservedSystemUtc = DateTime.UtcNow;
                        st.PendingEvents.Add(new PendingLockEvent(false, matched, DateTime.UtcNow, "Unlocked offline via HMAC key"));
                        SaveState(st);
                        await writer.WriteLineAsync("OK");
                        _logger.LogInformation("Device unlocked offline using counter {Counter}.", matched);
                    }
                    else
                    {
                        await writer.WriteLineAsync("INVALID");
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Inactivity lock pipe server iteration error.");
                    await Task.Delay(500, token);
                }
            }
        }, token);
    }

    private async Task TrySyncPolicyFromServerAsync(AgentCredentials creds, InactivityLockLocalState state, CancellationToken ct)
    {
        try
        {
            var baseUrl = creds.ServerUrl.TrimEnd('/');
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/v1/agent/inactivity-lock/sync");
            req.Headers.Add("X-Device-Id", creds.DeviceId.ToString());
            req.Headers.Add("X-Device-Secret", creds.DeviceSecret);

            using var resp = await _httpClient.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return;

            var sync = await resp.Content.ReadFromJsonAsync<AgentInactivityLockSyncPayload>(cancellationToken: ct);
            if (sync == null) return;

            state.IsEnabled = sync.IsEnabled;
            state.PolicyMode = sync.PolicyMode;
            state.MaxOfflineMinutes = sync.MaxOfflineMinutes;
            state.CutoffAtUtc = sync.CutoffAtUtc;
            state.UnlockSecret = sync.UnlockSecret;
            if (sync.MinAcceptedCounter > state.MinAcceptedCounter)
                state.MinAcceptedCounter = sync.MinAcceptedCounter;
            state.LastSuccessfulSyncUtc = DateTime.UtcNow;

            if (!sync.IsEnabled && state.IsLocked)
            {
                state.IsLocked = false;
                state.LockReason = null;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Inactivity lock sync skipped (offline or server unreachable).");
        }
    }

    private async Task TryFlushPendingEventsAsync(AgentCredentials creds, InactivityLockLocalState state, CancellationToken ct)
    {
        if (state.PendingEvents.Count == 0)
            return;

        var baseUrl = creds.ServerUrl.TrimEnd('/');
        var remaining = new List<PendingLockEvent>();
        foreach (var ev in state.PendingEvents)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/v1/agent/inactivity-lock/event");
                req.Headers.Add("X-Device-Id", creds.DeviceId.ToString());
                req.Headers.Add("X-Device-Secret", creds.DeviceSecret);
                req.Content = JsonContent.Create(ev);

                using var resp = await _httpClient.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode)
                    remaining.Add(ev);
            }
            catch
            {
                remaining.Add(ev);
            }
        }
        state.PendingEvents = remaining;
    }

    private bool IsServerUrlAllowed(string serverUrl)
    {
        if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out var uri))
            return false;
        if (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return true;
        return _configuration.GetValue("AllowInsecureHttpInDev", false)
            && uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);
    }

    private InactivityLockLocalState? LoadState()
    {
        lock (_stateLock)
        {
            if (!File.Exists(_stateFilePath)) return null;
            try
            {
                var protectedBytes = File.ReadAllBytes(_stateFilePath);
                var plain = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.LocalMachine);
                return JsonSerializer.Deserialize<InactivityLockLocalState>(Encoding.UTF8.GetString(plain));
            }
            catch
            {
                return null;
            }
        }
    }

    private void SaveState(InactivityLockLocalState state)
    {
        lock (_stateLock)
        {
            var json = JsonSerializer.Serialize(state);
            var plain = Encoding.UTF8.GetBytes(json);
            var protectedBytes = ProtectedData.Protect(plain, null, DataProtectionScope.LocalMachine);
            var temp = $"{_stateFilePath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(temp, protectedBytes);
            File.Move(temp, _stateFilePath, overwrite: true);
        }
    }

    public sealed class InactivityLockLocalState
    {
        public bool IsEnabled { get; set; }
        public int PolicyMode { get; set; } = 1;
        public int? MaxOfflineMinutes { get; set; }
        public DateTime? CutoffAtUtc { get; set; }
        public DateTime LastSuccessfulSyncUtc { get; set; }
        public DateTime LastObservedSystemUtc { get; set; }
        public string? UnlockSecret { get; set; }
        public long MinAcceptedCounter { get; set; } = 1;
        public bool IsLocked { get; set; }
        public string? LockReason { get; set; }
        public List<PendingLockEvent> PendingEvents { get; set; } = [];
    }

    public record PendingLockEvent(bool IsLocked, long? CounterUsed, DateTime EventAtUtc, string? Reason);

    private sealed record AgentInactivityLockSyncPayload(
        bool IsEnabled,
        int PolicyMode,
        int? MaxOfflineMinutes,
        DateTime? CutoffAtUtc,
        string UnlockSecret,
        long MinAcceptedCounter,
        DateTime ServerUtcNow
    );
}
