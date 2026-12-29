using OmniAsset.Domain.Common;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Domain.Entities;

public class InactivityLockPolicy : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public Guid? DeviceId { get; set; }
    public Device? Device { get; set; }

    public bool IsEnabled { get; set; }
    public InactivityPolicyMode PolicyMode { get; set; } = InactivityPolicyMode.Duration;
    public int? MaxOfflineMinutes { get; set; }
    public DateTime? CutoffAtUtc { get; set; }

    public Guid? UpdatedByUserId { get; set; }
    public string? UpdatedByEmail { get; set; }
}

public class DeviceInactivityLockState : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;

    public string UnlockSecretProtected { get; set; } = string.Empty;
    public long UnlockCounter { get; set; } = 1;
    public bool IsOfflineLockTriggered { get; set; }
    public DateTime? LastLockEventAtUtc { get; set; }
    public DateTime? LastUnlockAtUtc { get; set; }
    public string? LastUnlockReason { get; set; }
}

public class DeviceUnlockKeyLog : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;

    public Guid GeneratedByUserId { get; set; }
    public string GeneratedByEmail { get; set; } = string.Empty;
    public DateTime GeneratedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public long CounterUsed { get; set; }
    public DateTime? UnlockedAtUtc { get; set; }
    public string? UnlockNotes { get; set; }
}
