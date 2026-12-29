using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.DTOs;

public record InactivityLockPolicyDto(
    Guid? Id,
    Guid? DeviceId,
    bool IsEnabled,
    InactivityPolicyMode PolicyMode,
    int? MaxOfflineMinutes,
    DateTime? CutoffAtUtc,
    string? UpdatedByEmail,
    DateTime? UpdatedAtUtc
);

public record UpdateInactivityLockPolicyRequest(
    bool IsEnabled,
    InactivityPolicyMode PolicyMode,
    int? MaxOfflineMinutes,
    DateTime? CutoffAtUtc
);

public record InactivityLockDeviceDto(
    Guid DeviceId,
    string Hostname,
    string? AssignedEmployeeName,
    string? Department,
    DateTime? LastHeartbeatUtc,
    int? ElapsedOfflineMinutes,
    bool HasDeviceOverride,
    bool IsEnabled,
    InactivityPolicyMode PolicyMode,
    int? EffectiveMaxOfflineMinutes,
    DateTime? EffectiveCutoffAtUtc,
    InactivityLockStatus Status,
    DateTime? LastLockEventAtUtc,
    DateTime? LastUnlockAtUtc
);

public record GeneratedUnlockKeyDto(
    Guid DeviceId,
    string Hostname,
    string UnlockKey,
    long CounterUsed,
    DateTime GeneratedAtUtc,
    DateTime ExpiresAtUtc
);

public record DeviceUnlockKeyLogDto(
    Guid Id,
    Guid DeviceId,
    string Hostname,
    string GeneratedByEmail,
    DateTime GeneratedAtUtc,
    DateTime? ExpiresAtUtc,
    long CounterUsed,
    DateTime? UnlockedAtUtc,
    string? UnlockNotes
);

public record AgentInactivityLockSyncDto(
    bool IsEnabled,
    InactivityPolicyMode PolicyMode,
    int? MaxOfflineMinutes,
    DateTime? CutoffAtUtc,
    string UnlockSecret,
    long MinAcceptedCounter,
    DateTime ServerUtcNow
);

public record AgentInactivityLockEventRequest(
    bool IsLocked,
    long? CounterUsed = null,
    DateTime? EventAtUtc = null,
    string? Reason = null
);
