using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Win32;
using OmniAsset.Agent.Models;

namespace OmniAsset.Agent.Services;

[SupportedOSPlatform("windows")]
public class WallpaperPolicyService
{
    private const string SystemPolicyKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string PersonalizationCspKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP";
    private const string CurrentVersionKeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    private static readonly JsonSerializerOptions HandoffJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly ILogger<WallpaperPolicyService> _logger;
    private readonly IConfiguration _configuration;
    private readonly HttpClient _httpClient;
    private readonly Func<string, string, HelperDispatchResult> _dispatchHelper;
    private readonly string _wallpaperDir;
    private readonly string _activeStatePath;
    private readonly string _baselineStatePath;
    private readonly string _lastAppliedMetaPath;

    private string? _lastWallpaperHash;
    private int? _lastLockScreenStatus;
    private string? _lastLockScreenMessage;
    private string? _lastScreenLockHash;
    private int? _lastAppliedInactivitySecs;

    public WallpaperPolicyService(
        ILogger<WallpaperPolicyService> logger,
        IConfiguration configuration,
        HttpClient? httpClient = null,
        Func<string, string, HelperDispatchResult>? dispatchHelper = null)
    {
        _logger = logger;
        _configuration = configuration;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _dispatchHelper = dispatchHelper ?? ((helperPath, versionHash) => SessionLauncher.LaunchHelperInActiveSessions(helperPath, versionHash, _logger));

        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        _wallpaperDir = Path.Combine(programData, "OmniAsset", "Wallpapers");
        _activeStatePath = Path.Combine(_wallpaperDir, "active-wallpaper.json");
        _baselineStatePath = Path.Combine(_wallpaperDir, "baseline-state.json");
        _lastAppliedMetaPath = Path.Combine(_wallpaperDir, "applied-policy-meta.json");
    }

    public static string SerializeActiveWallpaperState(ActiveWallpaperState state) =>
        JsonSerializer.Serialize(state, HandoffJsonOptions);

    public static ActiveWallpaperState? DeserializeActiveWallpaperState(string json) =>
        JsonSerializer.Deserialize<ActiveWallpaperState>(json, HandoffJsonOptions);

    public bool IsServerUrlAllowed(string serverUrl)
    {
        if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out var uri))
            return false;

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return true;

        var allowInsecure = _configuration.GetValue("AllowInsecureHttpInDev", false);
        return allowInsecure && string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);
    }

    public static bool VerifyFileSha256(string filePath, string expectedSha256)
    {
        if (!File.Exists(filePath) || string.IsNullOrWhiteSpace(expectedSha256))
            return false;

        using var stream = File.OpenRead(filePath);
        var actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        return string.Equals(actual, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static (string EditionId, string ProductName) ReadWindowsEdition()
    {
        using var key = Registry.LocalMachine.OpenSubKey(CurrentVersionKeyPath, writable: false);
        var edition = key?.GetValue("EditionID")?.ToString() ?? "Unknown";
        var product = key?.GetValue("ProductName")?.ToString() ?? "Windows";
        return (edition, product);
    }

    public static bool IsLockScreenPolicySupported(string editionId)
    {
        if (string.IsNullOrWhiteSpace(editionId))
            return false;

        return editionId.Contains("Enterprise", StringComparison.OrdinalIgnoreCase)
            || editionId.Contains("Education", StringComparison.OrdinalIgnoreCase)
            || editionId.Contains("Server", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsProEdition(string editionId) =>
        !string.IsNullOrWhiteSpace(editionId) &&
        editionId.Contains("Professional", StringComparison.OrdinalIgnoreCase);

    public async Task SyncOnceAsync(AgentCredentials creds, CancellationToken ct)
    {
        if (!IsServerUrlAllowed(creds.ServerUrl))
        {
            _logger.LogWarning("Wallpaper policy sync blocked: HTTPS is required (set AllowInsecureHttpInDev: true for local HTTP dev). ServerUrl: {Url}", creds.ServerUrl);
            return;
        }

        EnsureProtectedDirectory();
        LoadLastAppliedMeta();

        var baseUrl = creds.ServerUrl.TrimEnd('/');
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/v1/agent/wallpapers/effective");
        req.Headers.Add("X-Device-Id", creds.DeviceId.ToString());
        req.Headers.Add("X-Device-Secret", creds.DeviceSecret);

        using var resp = await _httpClient.SendAsync(req, ct);
        if (resp.StatusCode == HttpStatusCode.NoContent)
        {
            return;
        }

        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _logger.LogWarning("Wallpaper policy check rejected (HTTP {Code}).", resp.StatusCode);
            return;
        }

        resp.EnsureSuccessStatusCode();
        var policy = await resp.Content.ReadFromJsonAsync<EffectivePolicyResponseDto>(cancellationToken: ct);
        if (policy == null)
            return;

        var (editionId, productName) = ReadWindowsEdition();
        var detectedEdition = $"{productName} ({editionId})";

        var desktopStatus = WallpaperApplyStatusCode.NotConfigured;
        var lockScreenStatus = WallpaperApplyStatusCode.NotConfigured;
        var screenLockStatus = ScreenLockApplyStatusCode.NotConfigured;
        string? desktopErr = null;
        string? lockErr = null;
        string? screenLockErr = null;
        bool conflictDetected = false;
        var conflictNotes = new List<string>();

        // 1. Check for external GPO/Intune overwrite on InactivityTimeoutSecs
        if (_lastAppliedInactivitySecs.HasValue && policy.ScreenLock is { ResetScreenLockTimeout: false })
        {
            var currentVal = ReadInactivityTimeoutSecs();
            if (currentVal != _lastAppliedInactivitySecs.Value)
            {
                conflictDetected = true;
                conflictNotes.Add($"InactivityTimeoutSecs was externally modified (expected {_lastAppliedInactivitySecs.Value}, found {currentVal?.ToString() ?? "null"}).");
            }
        }

        // 2. Wallpaper & Lock Screen Processing
        if (policy.Wallpaper != null)
        {
            var wp = policy.Wallpaper;
            if (wp.ResetDesktop || wp.ResetLockScreen)
            {
                if (!string.Equals(_lastWallpaperHash, wp.VersionHash, StringComparison.OrdinalIgnoreCase))
                {
                    if (wp.ResetDesktop)
                    {
                        WriteActiveWallpaperState(new ActiveWallpaperState(
                            wp.VersionHash, null, null, null, WallpaperStyleOption.Fill, true, DateTime.UtcNow,
                            null, null, false, wp.ResetLockScreen, false));
                        var resetDispatch = DispatchUserSessionHelper(wp.VersionHash ?? string.Empty);
                        if (resetDispatch.ConflictDetected)
                        {
                            desktopStatus = WallpaperApplyStatusCode.ConflictDetected;
                            conflictDetected = true;
                            conflictNotes.Add(resetDispatch.Message);
                        }
                        else if (!resetDispatch.Succeeded)
                        {
                            desktopStatus = WallpaperApplyStatusCode.Failed;
                            desktopErr = resetDispatch.Message;
                        }
                        else
                        {
                            desktopStatus = WallpaperApplyStatusCode.Reset;
                        }
                    }

                    if (wp.ResetLockScreen)
                    {
                        ClearPersonalizationCspLockScreen();
                        lockScreenStatus = WallpaperApplyStatusCode.Reset;
                    }

                    _lastWallpaperHash = wp.VersionHash;
                }
                else
                {
                    desktopStatus = wp.ResetDesktop ? WallpaperApplyStatusCode.Reset : WallpaperApplyStatusCode.NotConfigured;
                    lockScreenStatus = wp.ResetLockScreen ? WallpaperApplyStatusCode.Reset : WallpaperApplyStatusCode.NotConfigured;
                }
            }
            else if (wp.TemplateId.HasValue && !string.IsNullOrWhiteSpace(wp.DesktopDownloadPath) && !string.IsNullOrWhiteSpace(wp.DesktopSha256Hash))
            {
                var desktopExt = GuessExtensionFromHashOrDefault(".jpg");
                var (localDesktopPath, desktopDownloadErr) = FindExistingVerifiedFile(wp.TemplateId.Value, "desktop", wp.DesktopSha256Hash) is { } existingDesktop
                    ? (existingDesktop, null)
                    : await DownloadAndVerifyAsync(baseUrl, creds, wp.DesktopDownloadPath, wp.TemplateId.Value, "desktop", wp.DesktopSha256Hash, desktopExt, ct);

                // Resolve & download lock screen image independently before dispatching helper
                string? activeLockPath = null;
                var lockWanted = wp.ApplyLockScreen && !string.IsNullOrWhiteSpace(wp.LockScreenDownloadPath) && !string.IsNullOrWhiteSpace(wp.LockScreenSha256Hash);
                if (lockWanted)
                {
                    var (foundOrDownloadedLock, lockDownloadErr) = FindExistingVerifiedFile(wp.TemplateId.Value, "lockscreen", wp.LockScreenSha256Hash!) is { } existingLock
                        ? (existingLock, null)
                        : await DownloadAndVerifyAsync(baseUrl, creds, wp.LockScreenDownloadPath!, wp.TemplateId.Value, "lockscreen", wp.LockScreenSha256Hash!, ".jpg", ct);
                    activeLockPath = foundOrDownloadedLock;

                    if (activeLockPath == null)
                    {
                        lockScreenStatus = WallpaperApplyStatusCode.Failed;
                        lockErr = lockDownloadErr ?? "Lock screen image download failed or SHA-256 verification failed.";
                    }
                }

                var isEnterpriseOrEdu = IsLockScreenPolicySupported(editionId);
                var applyLockInUserSession = lockWanted && activeLockPath != null && !isEnterpriseOrEdu;

                if (localDesktopPath == null)
                {
                    desktopStatus = WallpaperApplyStatusCode.Failed;
                    desktopErr = desktopDownloadErr ?? "Desktop wallpaper download failed or SHA-256 verification failed.";
                }
                else
                {
                    if (!string.Equals(_lastWallpaperHash, wp.VersionHash, StringComparison.OrdinalIgnoreCase))
                    {
                        WriteActiveWallpaperState(new ActiveWallpaperState(
                            wp.VersionHash,
                            wp.TemplateId,
                            Path.GetFullPath(localDesktopPath),
                            wp.DesktopSha256Hash,
                            wp.WallpaperStyle,
                            false,
                            DateTime.UtcNow,
                            activeLockPath != null ? Path.GetFullPath(activeLockPath) : null,
                            wp.LockScreenSha256Hash,
                            string.Equals(wp.LockScreenSha256Hash, wp.DesktopSha256Hash, StringComparison.OrdinalIgnoreCase),
                            false,
                            applyLockInUserSession));

                        var dispatch = DispatchUserSessionHelper(wp.VersionHash ?? string.Empty);
                        if (dispatch.ConflictDetected)
                        {
                            desktopStatus = WallpaperApplyStatusCode.ConflictDetected;
                            conflictDetected = true;
                            conflictNotes.Add(dispatch.Message);
                            desktopErr = dispatch.Message;
                        }
                        else if (!dispatch.Succeeded)
                        {
                            desktopStatus = WallpaperApplyStatusCode.Failed;
                            desktopErr = dispatch.Message;
                        }
                        else
                        {
                            desktopStatus = WallpaperApplyStatusCode.Applied;
                        }

                        if (lockWanted && activeLockPath != null)
                        {
                            if (isEnterpriseOrEdu)
                            {
                                var applied = TryApplyPersonalizationCspLockScreen(activeLockPath);
                                lockScreenStatus = applied ? WallpaperApplyStatusCode.Applied : WallpaperApplyStatusCode.Failed;
                                lockErr = applied ? null : "Failed to write PersonalizationCSP registry keys.";
                            }
                            else if (!dispatch.Dispatched)
                            {
                                lockScreenStatus = WallpaperApplyStatusCode.Pending;
                                lockErr = "No active interactive user session; lock screen queued for next user logon.";
                            }
                            else
                            {
                                (lockScreenStatus, lockErr) = dispatch.LockScreenStatus switch
                                {
                                    "Applied" => (WallpaperApplyStatusCode.Applied, dispatch.LockScreenMessage),
                                    "ConflictDetected" => (WallpaperApplyStatusCode.ConflictDetected, dispatch.LockScreenMessage),
                                    "Failed" => (WallpaperApplyStatusCode.Failed, dispatch.LockScreenMessage),
                                    _ => (WallpaperApplyStatusCode.Unsupported, dispatch.LockScreenMessage ?? $"Lock screen change unsupported on {detectedEdition}.")
                                };
                                if (lockScreenStatus == WallpaperApplyStatusCode.ConflictDetected && !string.IsNullOrWhiteSpace(lockErr))
                                {
                                    conflictDetected = true;
                                    conflictNotes.Add(lockErr);
                                }
                            }
                        }
                    }
                    else
                    {
                        desktopStatus = WallpaperApplyStatusCode.Applied;
                        if (lockWanted)
                        {
                            lockScreenStatus = _lastLockScreenStatus.HasValue
                                ? (WallpaperApplyStatusCode)_lastLockScreenStatus.Value
                                : WallpaperApplyStatusCode.Applied;
                            lockErr = _lastLockScreenMessage;
                        }
                    }
                }

                if (desktopStatus == WallpaperApplyStatusCode.Applied)
                {
                    _lastWallpaperHash = wp.VersionHash;
                    _lastLockScreenStatus = (int)lockScreenStatus;
                    _lastLockScreenMessage = lockErr;
                    CleanupUnusedCachedImages(localDesktopPath, activeLockPath);
                }
            }
        }

        // 3. Screen Lock Time Policy Processing (independent)
        if (policy.ScreenLock != null)
        {
            var sl = policy.ScreenLock;
            if (sl.ResetScreenLockTimeout)
            {
                if (!string.Equals(_lastScreenLockHash, sl.VersionHash, StringComparison.OrdinalIgnoreCase))
                {
                    RestoreBaselineScreenLock();
                    _lastAppliedInactivitySecs = null;
                    _lastScreenLockHash = sl.VersionHash;
                }
                screenLockStatus = ScreenLockApplyStatusCode.Reset;
            }
            else
            {
                try
                {
                    CaptureBaselineOnceIfMissing();
                    if (!string.Equals(_lastScreenLockHash, sl.VersionHash, StringComparison.OrdinalIgnoreCase) || conflictDetected)
                    {
                        ApplyInactivityTimeout(sl.InactivityTimeoutSecs);
                        ApplyPowerCfgTimeouts(sl.MonitorTimeoutAcMinutes, sl.MonitorTimeoutDcMinutes);
                        _lastAppliedInactivitySecs = sl.InactivityTimeoutSecs;
                        _lastScreenLockHash = sl.VersionHash;
                    }

                    screenLockStatus = conflictDetected
                        ? ScreenLockApplyStatusCode.ConflictDetected
                        : ScreenLockApplyStatusCode.Applied;
                    if (conflictDetected)
                        screenLockErr = string.Join(" ", conflictNotes);
                }
                catch (Exception ex)
                {
                    screenLockStatus = ScreenLockApplyStatusCode.Failed;
                    screenLockErr = ex.Message;
                    _logger.LogError(ex, "Failed to apply screen lock policy.");
                }
            }
        }

        SaveLastAppliedMeta();

        var report = new WallpaperStatusReportPayload(
            EffectiveWallpaperRuleId: policy.Wallpaper?.RuleId,
            EffectiveWallpaperTemplateId: policy.Wallpaper?.TemplateId,
            WallpaperVersionHash: policy.Wallpaper?.VersionHash,
            EffectiveScreenLockRuleId: policy.ScreenLock?.RuleId,
            EffectiveScreenLockTemplateId: policy.ScreenLock?.TemplateId,
            ScreenLockVersionHash: policy.ScreenLock?.VersionHash,
            DesktopStatus: desktopStatus,
            LockScreenStatus: lockScreenStatus,
            ScreenLockStatus: screenLockStatus,
            DetectedOsEdition: detectedEdition,
            AppliedInactivityTimeoutSecs: policy.ScreenLock?.ResetScreenLockTimeout == true ? 0 : policy.ScreenLock?.InactivityTimeoutSecs,
            AppliedMonitorTimeoutAcMinutes: policy.ScreenLock?.MonitorTimeoutAcMinutes,
            AppliedMonitorTimeoutDcMinutes: policy.ScreenLock?.MonitorTimeoutDcMinutes,
            DesktopErrorMessage: desktopErr,
            LockScreenErrorMessage: lockErr,
            ScreenLockErrorMessage: screenLockErr,
            PolicyConflictDetected: conflictDetected,
            ConflictDetails: conflictNotes.Count > 0 ? string.Join(" ", conflictNotes) : null
        );

        await ReportStatusAsync(baseUrl, creds, report, ct);
    }

    private async Task<(string? Path, string? ErrorReason)> DownloadAndVerifyAsync(
        string baseUrl,
        AgentCredentials creds,
        string downloadPath,
        Guid templateId,
        string kind,
        string expectedSha256,
        string defaultExt,
        CancellationToken ct)
    {
        var fullUrl = $"{baseUrl}{downloadPath}";
        if (!IsServerUrlAllowed(fullUrl))
            return (null, $"Download blocked: HTTPS is required (AllowInsecureHttpInDev is false) for {fullUrl}.");

        using var req = new HttpRequestMessage(HttpMethod.Get, fullUrl);
        req.Headers.Add("X-Device-Id", creds.DeviceId.ToString());
        req.Headers.Add("X-Device-Secret", creds.DeviceSecret);

        using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
            return (null, $"HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase}) downloading {kind} image.");

        var ext = resp.Content.Headers.ContentType?.MediaType switch
        {
            "image/png" => ".png",
            "image/bmp" or "image/x-ms-bmp" => ".bmp",
            _ => defaultExt
        };

        var hash8 = expectedSha256.Length >= 8 ? expectedSha256[..8].ToLowerInvariant() : expectedSha256.ToLowerInvariant();
        var targetPath = Path.Combine(_wallpaperDir, $"{templateId:N}-{kind}-{hash8}{ext}");
        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await resp.Content.CopyToAsync(fs, ct);
            }

            if (!VerifyFileSha256(tempPath, expectedSha256))
            {
                _logger.LogError("SHA-256 verification failed for {Path}. Deleting corrupted file.", tempPath);
                File.Delete(tempPath);
                return (null, $"SHA-256 verification failed for {kind} image.");
            }

            File.Move(tempPath, targetPath, overwrite: true);
            return (targetPath, null);
        }
        catch (Exception ex)
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
            return (null, $"Error saving {kind} image: {ex.Message}");
        }
    }

    private string? FindExistingVerifiedFile(Guid templateId, string kind, string expectedSha256)
    {
        var hash8 = expectedSha256.Length >= 8 ? expectedSha256[..8].ToLowerInvariant() : expectedSha256.ToLowerInvariant();
        foreach (var ext in new[] { ".jpg", ".png", ".bmp" })
        {
            var candidate = Path.Combine(_wallpaperDir, $"{templateId:N}-{kind}-{hash8}{ext}");
            if (VerifyFileSha256(candidate, expectedSha256))
                return candidate;
        }
        return null;
    }

    private async Task ReportStatusAsync(string baseUrl, AgentCredentials creds, WallpaperStatusReportPayload report, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/v1/agent/wallpapers/status");
        req.Headers.Add("X-Device-Id", creds.DeviceId.ToString());
        req.Headers.Add("X-Device-Secret", creds.DeviceSecret);
        req.Content = JsonContent.Create(report);

        using var resp = await _httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            _logger.LogWarning("Failed to report wallpaper status (HTTP {Code}).", resp.StatusCode);
        }
    }

    private void EnsureProtectedDirectory()
    {
        if (!Directory.Exists(_wallpaperDir))
            Directory.CreateDirectory(_wallpaperDir);

        try
        {
            var dirInfo = new DirectoryInfo(_wallpaperDir);
            var security = dirInfo.GetAccessControl();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

            security.ResetAccessRule(new FileSystemAccessRule(systemSid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(adminsSid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(usersSid, FileSystemRights.ReadAndExecute,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));

            dirInfo.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not apply strict ACLs to {Dir} (may require elevation).", _wallpaperDir);
        }
    }

    private void WriteActiveWallpaperState(ActiveWallpaperState state)
    {
        var json = SerializeActiveWallpaperState(state);
        var temp = $"{_activeStatePath}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, _activeStatePath, overwrite: true);
    }

    private void CaptureBaselineOnceIfMissing()
    {
        if (File.Exists(_baselineStatePath))
            return;

        var current = ReadInactivityTimeoutSecs();
        var baseline = new BaselineSystemPolicyState(current, current.HasValue, DateTime.UtcNow);
        var temp = $"{_baselineStatePath}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(baseline));
        File.Move(temp, _baselineStatePath, overwrite: true);
    }

    private void RestoreBaselineScreenLock()
    {
        if (!File.Exists(_baselineStatePath))
        {
            ApplyInactivityTimeout(0);
            return;
        }

        var baseline = JsonSerializer.Deserialize<BaselineSystemPolicyState>(File.ReadAllText(_baselineStatePath));
        if (baseline is { HadInactivityTimeoutValue: true, OriginalInactivityTimeoutSecs: not null })
        {
            ApplyInactivityTimeout(baseline.OriginalInactivityTimeoutSecs.Value);
        }
        else
        {
            using var key = Registry.LocalMachine.OpenSubKey(SystemPolicyKeyPath, writable: true);
            key?.DeleteValue("InactivityTimeoutSecs", throwOnMissingValue: false);
        }
    }

    private static int? ReadInactivityTimeoutSecs()
    {
        using var key = Registry.LocalMachine.OpenSubKey(SystemPolicyKeyPath, writable: false);
        var val = key?.GetValue("InactivityTimeoutSecs");
        return val is int i ? i : null;
    }

    private static void ApplyInactivityTimeout(int seconds)
    {
        using var key = Registry.LocalMachine.CreateSubKey(SystemPolicyKeyPath, writable: true)
            ?? throw new InvalidOperationException("Unable to open HKLM System policy key.");
        key.SetValue("InactivityTimeoutSecs", seconds, RegistryValueKind.DWord);

        var readBack = key.GetValue("InactivityTimeoutSecs");
        if (readBack is not int verified || verified != seconds)
            throw new InvalidOperationException("Registry verification failed for InactivityTimeoutSecs.");
    }

    private static void ApplyPowerCfgTimeouts(int? acMinutes, int? dcMinutes)
    {
        if (acMinutes.HasValue && acMinutes.Value >= 0)
            RunPowerCfg("/change", "monitor-timeout-ac", acMinutes.Value.ToString());

        if (dcMinutes.HasValue && dcMinutes.Value >= 0)
            RunPowerCfg("/change", "monitor-timeout-dc", dcMinutes.Value.ToString());
    }

    private static void RunPowerCfg(params string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "powercfg.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start powercfg.exe.");
        proc.WaitForExit(10000);
        if (proc.ExitCode != 0)
        {
            var err = proc.StandardError.ReadToEnd();
            throw new InvalidOperationException($"powercfg exited with code {proc.ExitCode}: {err}");
        }
    }

    private static bool TryApplyPersonalizationCspLockScreen(string localImagePath)
    {
        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(PersonalizationCspKeyPath, writable: true);
            if (key == null) return false;
            key.SetValue("LockScreenImagePath", localImagePath, RegistryValueKind.String);
            key.SetValue("LockScreenImageUrl", localImagePath, RegistryValueKind.String);
            key.SetValue("LockScreenImageStatus", 1, RegistryValueKind.DWord);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void ClearPersonalizationCspLockScreen()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(PersonalizationCspKeyPath, writable: true);
            if (key == null) return;
            key.DeleteValue("LockScreenImagePath", throwOnMissingValue: false);
            key.DeleteValue("LockScreenImageUrl", throwOnMissingValue: false);
            key.DeleteValue("LockScreenImageStatus", throwOnMissingValue: false);
        }
        catch
        {
            // Ignore if key does not exist
        }
    }

    private HelperDispatchResult DispatchUserSessionHelper(string versionHash)
    {
        var helperPath = Path.Combine(AppContext.BaseDirectory, "OmniAsset.WallpaperHelper.exe");
        return _dispatchHelper(helperPath, versionHash);
    }

    private void CleanupUnusedCachedImages(string? keepDesktopPath, string? keepLockPath)
    {
        try
        {
            if (!Directory.Exists(_wallpaperDir))
                return;

            var keepSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(keepDesktopPath)) keepSet.Add(Path.GetFullPath(keepDesktopPath));
            if (!string.IsNullOrWhiteSpace(keepLockPath)) keepSet.Add(Path.GetFullPath(keepLockPath));

            foreach (var file in Directory.GetFiles(_wallpaperDir))
            {
                var ext = Path.GetExtension(file);
                if (!ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".png", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!keepSet.Contains(Path.GetFullPath(file)))
                {
                    try { File.Delete(file); } catch { /* ignore in-use files */ }
                }
            }
        }
        catch { /* ignore cleanup errors */ }
    }

    private void LoadLastAppliedMeta()
    {
        if (!File.Exists(_lastAppliedMetaPath)) return;
        try
        {
            var meta = JsonSerializer.Deserialize<AppliedMeta>(File.ReadAllText(_lastAppliedMetaPath));
            if (meta != null)
            {
                _lastWallpaperHash = meta.WallpaperHash;
                _lastLockScreenStatus = meta.LastLockScreenStatus;
                _lastLockScreenMessage = meta.LastLockScreenMessage;
                _lastScreenLockHash = meta.ScreenLockHash;
                _lastAppliedInactivitySecs = meta.LastAppliedInactivitySecs;
            }
        }
        catch { /* ignore corrupt meta */ }
    }

    private void SaveLastAppliedMeta()
    {
        var meta = new AppliedMeta(_lastWallpaperHash, _lastScreenLockHash, _lastAppliedInactivitySecs, _lastLockScreenStatus, _lastLockScreenMessage);
        var temp = $"{_lastAppliedMetaPath}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(meta));
        File.Move(temp, _lastAppliedMetaPath, overwrite: true);
    }

    private static string GuessExtensionFromHashOrDefault(string fallback) => fallback;

    private record AppliedMeta(
        string? WallpaperHash,
        string? ScreenLockHash,
        int? LastAppliedInactivitySecs,
        int? LastLockScreenStatus = null,
        string? LastLockScreenMessage = null);
}
