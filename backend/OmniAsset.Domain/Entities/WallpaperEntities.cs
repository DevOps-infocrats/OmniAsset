using OmniAsset.Domain.Common;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Domain.Entities;

public class WallpaperTemplate : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    // Desktop Image
    public string DesktopFileName { get; set; } = string.Empty;
    public string DesktopStoragePath { get; set; } = string.Empty;
    public string DesktopContentType { get; set; } = string.Empty;
    public long DesktopFileSizeBytes { get; set; }
    public string DesktopSha256Hash { get; set; } = string.Empty;
    public int DesktopWidth { get; set; }
    public int DesktopHeight { get; set; }
    public WallpaperStyle WallpaperStyle { get; set; } = WallpaperStyle.Fill;

    // Optional Lock Screen Image
    public string? LockScreenFileName { get; set; }
    public string? LockScreenStoragePath { get; set; }
    public string? LockScreenContentType { get; set; }
    public long? LockScreenFileSizeBytes { get; set; }
    public string? LockScreenSha256Hash { get; set; }
    public int? LockScreenWidth { get; set; }
    public int? LockScreenHeight { get; set; }
    public bool UseDesktopImageForLockScreen { get; set; }

    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }
    public Guid CreatedByUserId { get; set; }
}

public class ScreenLockTemplate : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public int InactivityTimeoutSecs { get; set; }
    public int? MonitorTimeoutAcMinutes { get; set; }
    public int? MonitorTimeoutDcMinutes { get; set; }

    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }
    public Guid CreatedByUserId { get; set; }
}

public class DeviceConfigurationRule : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public ConfigurationRuleType RuleType { get; set; }
    public ConfigurationTargetType TargetType { get; set; }

    public Guid? TargetDeviceId { get; set; }
    public Device? TargetDevice { get; set; }

    public Guid? TargetDepartmentId { get; set; }
    public Department? TargetDepartment { get; set; }

    public Guid? WallpaperTemplateId { get; set; }
    public WallpaperTemplate? WallpaperTemplate { get; set; }

    public Guid? ScreenLockTemplateId { get; set; }
    public ScreenLockTemplate? ScreenLockTemplate { get; set; }

    public bool IsResetRule { get; set; }
    public DateTime? ScheduledAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid CreatedByUserId { get; set; }
}

public class DevicePolicyStatus : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;

    public Guid? EffectiveWallpaperRuleId { get; set; }
    public Guid? EffectiveWallpaperTemplateId { get; set; }
    public string? WallpaperVersionHash { get; set; }

    public Guid? EffectiveScreenLockRuleId { get; set; }
    public Guid? EffectiveScreenLockTemplateId { get; set; }
    public string? ScreenLockVersionHash { get; set; }

    public WallpaperApplyStatus DesktopStatus { get; set; } = WallpaperApplyStatus.NotConfigured;
    public WallpaperApplyStatus LockScreenStatus { get; set; } = WallpaperApplyStatus.NotConfigured;
    public ScreenLockApplyStatus ScreenLockStatus { get; set; } = ScreenLockApplyStatus.NotConfigured;

    public string? DetectedOsEdition { get; set; }
    public int? AppliedInactivityTimeoutSecs { get; set; }
    public int? AppliedMonitorTimeoutAcMinutes { get; set; }
    public int? AppliedMonitorTimeoutDcMinutes { get; set; }
    public string? DesktopErrorMessage { get; set; }
    public string? LockScreenErrorMessage { get; set; }
    public string? ScreenLockErrorMessage { get; set; }
    public bool PolicyConflictDetected { get; set; }
    public string? ConflictDetails { get; set; }

    public DateTime? LastCheckedAtUtc { get; set; }
    public DateTime? LastAppliedAtUtc { get; set; }
    public int AttemptCount { get; set; }
}
