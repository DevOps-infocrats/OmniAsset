using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface IInactivityLockService
{
    Task<InactivityLockPolicyDto> GetTenantPolicyAsync(CancellationToken ct = default);
    Task<InactivityLockPolicyDto> UpsertTenantPolicyAsync(UpdateInactivityLockPolicyRequest request, CancellationToken ct = default);
    Task<InactivityLockPolicyDto> SetDeviceOverrideAsync(Guid deviceId, UpdateInactivityLockPolicyRequest request, CancellationToken ct = default);
    Task ClearDeviceOverrideAsync(Guid deviceId, CancellationToken ct = default);
    Task<List<InactivityLockDeviceDto>> GetMonitoredDevicesAsync(string? search, InactivityLockStatus? status, CancellationToken ct = default);
    Task<GeneratedUnlockKeyDto> GenerateUnlockKeyAsync(Guid deviceId, CancellationToken ct = default);
    Task<List<DeviceUnlockKeyLogDto>> GetUnlockKeyHistoryAsync(Guid? deviceId, CancellationToken ct = default);

    // Agent endpoints (device-authenticated)
    Task<AgentInactivityLockSyncDto> GetAgentSyncAsync(Device device, CancellationToken ct = default);
    Task ReportAgentEventAsync(Device device, AgentInactivityLockEventRequest request, CancellationToken ct = default);
}

public class InactivityLockService : IInactivityLockService
{
    private const string Base32Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IOrgKeyProtector _protector;
    private readonly IAuditService _auditService;

    public InactivityLockService(
        IAppDbContext db,
        ITenantContext tenantContext,
        IOrgKeyProtector protector,
        IAuditService auditService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _protector = protector;
        _auditService = auditService;
    }

    private Guid RequireTenantId() =>
        _tenantContext.CurrentTenantId ?? throw new TenantIsolationException("Tenant context is required.");

    private Guid RequireUserId() =>
        _tenantContext.CurrentUserId ?? throw new UnauthorizedException("User identity is required.");

    private void RequireReadAccess()
    {
        if (_tenantContext.IsPlatformAdmin)
            throw new TenantIsolationException("Platform operators must use tenant-scoped credentials.");
        var role = _tenantContext.CurrentTenantRole;
        if (role is not (TenantRole.TenantAdmin or TenantRole.ItManager or TenantRole.Viewer))
            throw new TenantIsolationException("You do not have permission to view Inactivity Lock policies.");
    }

    private void RequireWriteAccess()
    {
        if (_tenantContext.IsPlatformAdmin)
            throw new TenantIsolationException("Platform operators cannot mutate tenant Inactivity Lock policies.");
        var role = _tenantContext.CurrentTenantRole;
        if (role is not (TenantRole.TenantAdmin or TenantRole.ItManager))
            throw new TenantIsolationException("Only TenantAdmin or ITManager can modify Inactivity Lock policies or generate unlock keys.");
    }

    public async Task<InactivityLockPolicyDto> GetTenantPolicyAsync(CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        var policy = await _db.InactivityLockPolicies
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.DeviceId == null, ct);

        return policy == null
            ? new InactivityLockPolicyDto(null, null, false, InactivityPolicyMode.Duration, null, null, null, null)
            : MapPolicyDto(policy);
    }

    public async Task<InactivityLockPolicyDto> UpsertTenantPolicyAsync(UpdateInactivityLockPolicyRequest request, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();
        var userId = RequireUserId();
        var userEmail = _tenantContext.CurrentUserEmail ?? "admin";

        ValidatePolicyRequest(request);

        var policy = await _db.InactivityLockPolicies
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.DeviceId == null, ct);

        var now = DateTime.UtcNow;
        var cutoffUtc = NormalizeUtc(request.CutoffAtUtc);

        if (policy == null)
        {
            policy = new InactivityLockPolicy
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                DeviceId = null,
                IsEnabled = request.IsEnabled,
                PolicyMode = request.PolicyMode,
                MaxOfflineMinutes = request.PolicyMode == InactivityPolicyMode.Duration ? request.MaxOfflineMinutes : null,
                CutoffAtUtc = request.PolicyMode == InactivityPolicyMode.CutoffDateTime ? cutoffUtc : null,
                UpdatedByUserId = userId,
                UpdatedByEmail = userEmail,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            _db.InactivityLockPolicies.Add(policy);
        }
        else
        {
            policy.IsEnabled = request.IsEnabled;
            policy.PolicyMode = request.PolicyMode;
            policy.MaxOfflineMinutes = request.PolicyMode == InactivityPolicyMode.Duration ? request.MaxOfflineMinutes : null;
            policy.CutoffAtUtc = request.PolicyMode == InactivityPolicyMode.CutoffDateTime ? cutoffUtc : null;
            policy.UpdatedByUserId = userId;
            policy.UpdatedByEmail = userEmail;
            policy.UpdatedAtUtc = now;
        }

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "InactivityLockTenantPolicyUpdated",
            nameof(InactivityLockPolicy),
            policy.Id.ToString(),
            null,
            new { policy.IsEnabled, policy.PolicyMode, policy.MaxOfflineMinutes, policy.CutoffAtUtc });

        return MapPolicyDto(policy);
    }

    public async Task<InactivityLockPolicyDto> SetDeviceOverrideAsync(Guid deviceId, UpdateInactivityLockPolicyRequest request, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();
        var userId = RequireUserId();
        var userEmail = _tenantContext.CurrentUserEmail ?? "admin";

        ValidatePolicyRequest(request);

        var device = await _db.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId && !d.IsRevoked, ct)
            ?? throw new NotFoundException(nameof(Device), deviceId);

        var policy = await _db.InactivityLockPolicies
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.DeviceId == device.Id, ct);

        var now = DateTime.UtcNow;
        var cutoffUtc = NormalizeUtc(request.CutoffAtUtc);

        if (policy == null)
        {
            policy = new InactivityLockPolicy
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                DeviceId = device.Id,
                IsEnabled = request.IsEnabled,
                PolicyMode = request.PolicyMode,
                MaxOfflineMinutes = request.PolicyMode == InactivityPolicyMode.Duration ? request.MaxOfflineMinutes : null,
                CutoffAtUtc = request.PolicyMode == InactivityPolicyMode.CutoffDateTime ? cutoffUtc : null,
                UpdatedByUserId = userId,
                UpdatedByEmail = userEmail,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            _db.InactivityLockPolicies.Add(policy);
        }
        else
        {
            policy.IsEnabled = request.IsEnabled;
            policy.PolicyMode = request.PolicyMode;
            policy.MaxOfflineMinutes = request.PolicyMode == InactivityPolicyMode.Duration ? request.MaxOfflineMinutes : null;
            policy.CutoffAtUtc = request.PolicyMode == InactivityPolicyMode.CutoffDateTime ? cutoffUtc : null;
            policy.UpdatedByUserId = userId;
            policy.UpdatedByEmail = userEmail;
            policy.UpdatedAtUtc = now;
        }

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "InactivityLockDeviceOverrideSet",
            nameof(InactivityLockPolicy),
            policy.Id.ToString(),
            null,
            new { device.Hostname, policy.IsEnabled, policy.PolicyMode, policy.MaxOfflineMinutes, policy.CutoffAtUtc });

        return MapPolicyDto(policy);
    }

    public async Task ClearDeviceOverrideAsync(Guid deviceId, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();

        var existing = await _db.InactivityLockPolicies
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.DeviceId == deviceId, ct);

        if (existing != null)
        {
            _db.InactivityLockPolicies.Remove(existing);
            await _db.SaveChangesAsync(ct);

            await _auditService.LogTenantActivityAsync(
                "InactivityLockDeviceOverrideCleared",
                nameof(InactivityLockPolicy),
                existing.Id.ToString(),
                null,
                new { deviceId });
        }
    }

    public async Task<List<InactivityLockDeviceDto>> GetMonitoredDevicesAsync(string? search, InactivityLockStatus? status, CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        var devicesQuery = _db.Devices
            .AsNoTracking()
            .Include(d => d.Asset)
                .ThenInclude(a => a!.Employee)
                    .ThenInclude(e => e!.Department)
            .Where(d => d.TenantId == tenantId && !d.IsRevoked);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            devicesQuery = devicesQuery.Where(d =>
                d.Hostname.ToLower().Contains(s)
                || (d.AssignedEmployeeName != null && d.AssignedEmployeeName.ToLower().Contains(s))
                || (d.Department != null && d.Department.ToLower().Contains(s)));
        }

        var devices = await devicesQuery.OrderBy(d => d.Hostname).ToListAsync(ct);
        var policies = await _db.InactivityLockPolicies.AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .ToListAsync(ct);

        var tenantDefault = policies.FirstOrDefault(p => p.DeviceId == null);
        var deviceOverrides = policies.Where(p => p.DeviceId.HasValue).ToDictionary(p => p.DeviceId!.Value);

        var states = await _db.DeviceInactivityLockStates.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .ToDictionaryAsync(s => s.DeviceId, ct);

        var now = DateTime.UtcNow;
        var list = devices.Select(d =>
        {
            var hasOverride = deviceOverrides.TryGetValue(d.Id, out var ov);
            var effective = hasOverride ? ov! : tenantDefault;
            states.TryGetValue(d.Id, out var st);

            var lastHb = d.LastHeartbeatUtc ?? d.LastScanUtc ?? d.CreatedAtUtc;
            var elapsedMins = (int)Math.Max(0, (now - lastHb).TotalMinutes);

            var computedStatus = ComputeStatus(effective, st, lastHb, now);
            return new InactivityLockDeviceDto(
                DeviceId: d.Id,
                Hostname: d.Hostname,
                AssignedEmployeeName: d.Asset?.Employee?.FullName ?? d.AssignedEmployeeName,
                Department: d.Asset?.Employee?.Department?.Name ?? d.Department,
                LastHeartbeatUtc: d.LastHeartbeatUtc,
                ElapsedOfflineMinutes: elapsedMins,
                HasDeviceOverride: hasOverride,
                IsEnabled: effective?.IsEnabled ?? false,
                PolicyMode: effective?.PolicyMode ?? InactivityPolicyMode.Duration,
                EffectiveMaxOfflineMinutes: effective?.MaxOfflineMinutes,
                EffectiveCutoffAtUtc: effective?.CutoffAtUtc,
                Status: computedStatus,
                LastLockEventAtUtc: st?.LastLockEventAtUtc,
                LastUnlockAtUtc: st?.LastUnlockAtUtc
            );
        }).ToList();

        if (status.HasValue)
            list = list.Where(x => x.Status == status.Value).ToList();

        return list;
    }

    public async Task<GeneratedUnlockKeyDto> GenerateUnlockKeyAsync(Guid deviceId, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();
        var userId = RequireUserId();
        var userEmail = _tenantContext.CurrentUserEmail ?? "admin";

        var device = await _db.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId && !d.IsRevoked, ct)
            ?? throw new NotFoundException(nameof(Device), deviceId);

        var (state, rawSecret) = await EnsureDeviceLockStateAsync(tenantId, device.Id, ct);
        var counter = state.UnlockCounter;
        state.UnlockCounter = counter + 1;
        state.UpdatedAtUtc = DateTime.UtcNow;

        var key = ComputeOfflineUnlockKey(rawSecret, device.Id, counter);
        var now = DateTime.UtcNow;
        var expiresAt = now.AddDays(30);

        _db.DeviceUnlockKeyLogs.Add(new DeviceUnlockKeyLog
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            DeviceId = device.Id,
            GeneratedByUserId = userId,
            GeneratedByEmail = userEmail,
            GeneratedAtUtc = now,
            ExpiresAtUtc = expiresAt,
            CounterUsed = counter,
            CreatedAtUtc = now
        });

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "InactivityUnlockKeyGenerated",
            nameof(DeviceUnlockKeyLog),
            device.Id.ToString(),
            null,
            new { device.Hostname, counter });

        return new GeneratedUnlockKeyDto(device.Id, device.Hostname, key, counter, now, expiresAt);
    }

    public async Task<List<DeviceUnlockKeyLogDto>> GetUnlockKeyHistoryAsync(Guid? deviceId, CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        var query = _db.DeviceUnlockKeyLogs
            .AsNoTracking()
            .Include(l => l.Device)
            .Where(l => l.TenantId == tenantId);

        if (deviceId.HasValue)
            query = query.Where(l => l.DeviceId == deviceId.Value);

        var logs = await query
            .OrderByDescending(l => l.GeneratedAtUtc)
            .Take(100)
            .ToListAsync(ct);

        return logs.Select(l => new DeviceUnlockKeyLogDto(
            l.Id, l.DeviceId, l.Device.Hostname, l.GeneratedByEmail,
            l.GeneratedAtUtc, l.ExpiresAtUtc, l.CounterUsed, l.UnlockedAtUtc, l.UnlockNotes
        )).ToList();
    }

    public async Task<AgentInactivityLockSyncDto> GetAgentSyncAsync(Device device, CancellationToken ct = default)
    {
        var policies = await _db.InactivityLockPolicies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.TenantId == device.TenantId && (p.DeviceId == null || p.DeviceId == device.Id))
            .ToListAsync(ct);

        var effective = policies.FirstOrDefault(p => p.DeviceId == device.Id)
            ?? policies.FirstOrDefault(p => p.DeviceId == null);

        var (state, rawSecret) = await EnsureDeviceLockStateAsync(device.TenantId, device.Id, ct);
        await _db.SaveChangesAsync(ct);

        var maxConsumedCounter = await _db.DeviceUnlockKeyLogs
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(l => l.TenantId == device.TenantId && l.DeviceId == device.Id && l.UnlockedAtUtc != null)
            .MaxAsync(l => (long?)l.CounterUsed, ct);

        var minAcceptedCounter = maxConsumedCounter.HasValue ? maxConsumedCounter.Value + 1 : 1;

        return new AgentInactivityLockSyncDto(
            IsEnabled: effective?.IsEnabled ?? false,
            PolicyMode: effective?.PolicyMode ?? InactivityPolicyMode.Duration,
            MaxOfflineMinutes: effective?.MaxOfflineMinutes,
            CutoffAtUtc: effective?.CutoffAtUtc,
            UnlockSecret: rawSecret,
            MinAcceptedCounter: minAcceptedCounter,
            ServerUtcNow: DateTime.UtcNow
        );
    }

    public async Task ReportAgentEventAsync(Device device, AgentInactivityLockEventRequest request, CancellationToken ct = default)
    {
        var (state, _) = await EnsureDeviceLockStateAsync(device.TenantId, device.Id, ct);
        var eventUtc = request.EventAtUtc.HasValue
            ? DateTime.SpecifyKind(request.EventAtUtc.Value, DateTimeKind.Utc)
            : DateTime.UtcNow;

        state.IsOfflineLockTriggered = request.IsLocked;
        state.UpdatedAtUtc = DateTime.UtcNow;

        if (request.IsLocked)
        {
            state.LastLockEventAtUtc = eventUtc;
        }
        else
        {
            state.LastUnlockAtUtc = eventUtc;
            state.LastUnlockReason = request.Reason;

            if (request.CounterUsed.HasValue)
            {
                var logEntry = await _db.DeviceUnlockKeyLogs
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(l =>
                        l.TenantId == device.TenantId
                        && l.DeviceId == device.Id
                        && l.CounterUsed == request.CounterUsed.Value, ct);

                if (logEntry != null)
                {
                    logEntry.UnlockedAtUtc = eventUtc;
                    logEntry.UnlockNotes = request.Reason;
                }
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    public static string ComputeOfflineUnlockKey(string unlockSecretBase64, Guid deviceId, long counter)
    {
        var secretBytes = Convert.FromBase64String(unlockSecretBase64);
        var message = Encoding.UTF8.GetBytes($"{deviceId:N}:{counter}");
        var hmac = HMACSHA256.HashData(secretBytes, message);
        var chars = EncodeBase32(hmac.AsSpan(0, 10));
        return $"{chars[..4]}-{chars[4..8]}-{chars[8..12]}-{chars[12..16]}";
    }

    public static bool VerifyOfflineUnlockKey(string unlockSecretBase64, Guid deviceId, long minCounter, string candidateKey, out long matchedCounter)
    {
        matchedCounter = 0;
        if (string.IsNullOrWhiteSpace(unlockSecretBase64) || string.IsNullOrWhiteSpace(candidateKey))
            return false;

        var normalizedCandidate = candidateKey.Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();
        if (normalizedCandidate.Length != 16)
            return false;

        for (long c = minCounter; c <= minCounter + 25; c++)
        {
            var expected = ComputeOfflineUnlockKey(unlockSecretBase64, deviceId, c).Replace("-", "");
            if (CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expected),
                Encoding.UTF8.GetBytes(normalizedCandidate)))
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

    private async Task<(DeviceInactivityLockState State, string RawSecret)> EnsureDeviceLockStateAsync(Guid tenantId, Guid deviceId, CancellationToken ct)
    {
        var state = await _db.DeviceInactivityLockStates
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.DeviceId == deviceId, ct);

        if (state != null)
        {
            try
            {
                var raw = _protector.Unprotect(state.UnlockSecretProtected);
                return (state, raw);
            }
            catch (CryptographicException)
            {
                var newSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                state.UnlockSecretProtected = _protector.Protect(newSecret);
                state.UpdatedAtUtc = DateTime.UtcNow;
                return (state, newSecret);
            }
        }

        var rawSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        state = new DeviceInactivityLockState
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            DeviceId = deviceId,
            UnlockSecretProtected = _protector.Protect(rawSecret),
            UnlockCounter = 1,
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.DeviceInactivityLockStates.Add(state);
        return (state, rawSecret);
    }

    private static InactivityLockStatus ComputeStatus(
        InactivityLockPolicy? effective,
        DeviceInactivityLockState? state,
        DateTime lastSyncUtc,
        DateTime nowUtc)
    {
        if (state?.IsOfflineLockTriggered == true)
            return InactivityLockStatus.Locked;

        if (effective == null || !effective.IsEnabled)
            return InactivityLockStatus.Disabled;

        if (effective.PolicyMode == InactivityPolicyMode.Duration && effective.MaxOfflineMinutes.HasValue)
        {
            var elapsed = (nowUtc - lastSyncUtc).TotalMinutes;
            if (elapsed >= effective.MaxOfflineMinutes.Value)
                return InactivityLockStatus.LockDue;
            if (elapsed >= effective.MaxOfflineMinutes.Value * 0.75)
                return InactivityLockStatus.Warning;
            return InactivityLockStatus.Active;
        }

        if (effective.PolicyMode == InactivityPolicyMode.CutoffDateTime && effective.CutoffAtUtc.HasValue)
        {
            if (nowUtc >= effective.CutoffAtUtc.Value && lastSyncUtc < effective.CutoffAtUtc.Value)
                return InactivityLockStatus.LockDue;
            if ((effective.CutoffAtUtc.Value - nowUtc).TotalHours <= 24 && lastSyncUtc < effective.CutoffAtUtc.Value)
                return InactivityLockStatus.Warning;
            return InactivityLockStatus.Active;
        }

        return InactivityLockStatus.Active;
    }

    private static void ValidatePolicyRequest(UpdateInactivityLockPolicyRequest request)
    {
        if (!request.IsEnabled)
            return;

        if (request.PolicyMode == InactivityPolicyMode.Duration)
        {
            if (!request.MaxOfflineMinutes.HasValue || request.MaxOfflineMinutes.Value < 1)
                throw new ValidationException("MaxOfflineMinutes must be at least 1 minute when Duration mode is enabled.");
        }
        else if (request.PolicyMode == InactivityPolicyMode.CutoffDateTime)
        {
            if (!request.CutoffAtUtc.HasValue)
                throw new ValidationException("CutoffAtUtc is required when CutoffDateTime mode is enabled.");
        }
    }

    private static DateTime? NormalizeUtc(DateTime? dt)
    {
        if (!dt.HasValue) return null;
        return dt.Value.Kind switch
        {
            DateTimeKind.Utc => dt.Value,
            DateTimeKind.Local => dt.Value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt.Value, DateTimeKind.Utc)
        };
    }

    private static InactivityLockPolicyDto MapPolicyDto(InactivityLockPolicy p) => new(
        p.Id, p.DeviceId, p.IsEnabled, p.PolicyMode, p.MaxOfflineMinutes,
        p.CutoffAtUtc, p.UpdatedByEmail, p.UpdatedAtUtc ?? p.CreatedAtUtc);
}
