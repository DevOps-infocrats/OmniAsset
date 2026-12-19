using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.DTOs;

public record WallpaperTemplateDto(
    Guid Id,
    string Name,
    string? Description,
    string DesktopFileName,
    string DesktopContentType,
    long DesktopFileSizeBytes,
    string DesktopSha256Hash,
    int DesktopWidth,
    int DesktopHeight,
    WallpaperStyle WallpaperStyle,
    string? LockScreenFileName,
    string? LockScreenContentType,
    long? LockScreenFileSizeBytes,
    string? LockScreenSha256Hash,
    int? LockScreenWidth,
    int? LockScreenHeight,
    bool UseDesktopImageForLockScreen,
    bool IsActive,
    bool IsTenantDefault,
    int ActiveRuleCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc
);

public record CreateWallpaperTemplateInput(
    string Name,
    string? Description,
    WallpaperStyle WallpaperStyle,
    bool UseDesktopImageForLockScreen,
    bool ApplyToAllDevices,
    DateTime? ScheduledAtUtc,
    string DesktopFileName,
    string? DesktopContentType,
    Stream DesktopStream,
    string? LockScreenFileName = null,
    string? LockScreenContentType = null,
    Stream? LockScreenStream = null
);

public record UpdateWallpaperTemplateInput(
    string Name,
    string? Description,
    WallpaperStyle WallpaperStyle,
    bool UseDesktopImageForLockScreen,
    bool IsActive,
    string? DesktopFileName = null,
    string? DesktopContentType = null,
    Stream? DesktopStream = null,
    string? LockScreenFileName = null,
    string? LockScreenContentType = null,
    Stream? LockScreenStream = null,
    bool RemoveLockScreenImage = false
);

public record ScreenLockTemplateDto(
    Guid Id,
    string Name,
    string? Description,
    int InactivityTimeoutSecs,
    int? MonitorTimeoutAcMinutes,
    int? MonitorTimeoutDcMinutes,
    bool IsActive,
    bool IsTenantDefault,
    int ActiveRuleCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc
);

public record CreateScreenLockTemplateRequest(
    string Name,
    string? Description,
    int InactivityTimeoutSecs,
    int? MonitorTimeoutAcMinutes,
    int? MonitorTimeoutDcMinutes,
    bool ApplyToAllDevices = false,
    DateTime? ScheduledAtUtc = null
);

public record UpdateScreenLockTemplateRequest(
    string Name,
    string? Description,
    int InactivityTimeoutSecs,
    int? MonitorTimeoutAcMinutes,
    int? MonitorTimeoutDcMinutes,
    bool IsActive = true
);

public record DeviceConfigurationRuleDto(
    Guid Id,
    ConfigurationRuleType RuleType,
    ConfigurationTargetType TargetType,
    Guid? TargetDeviceId,
    string? TargetDeviceHostname,
    Guid? TargetDepartmentId,
    string? TargetDepartmentName,
    Guid? WallpaperTemplateId,
    string? WallpaperTemplateName,
    Guid? ScreenLockTemplateId,
    string? ScreenLockTemplateName,
    bool IsResetRule,
    DateTime? ScheduledAtUtc,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc
);

public record ApplyConfigurationRuleRequest(
    ConfigurationRuleType RuleType,
    ConfigurationTargetType TargetType,
    Guid? TargetDeviceId,
    Guid? TargetDepartmentId,
    Guid? WallpaperTemplateId,
    Guid? ScreenLockTemplateId,
    DateTime? ScheduledAtUtc = null,
    bool ReplaceOverrides = false
);

public record ResetDevicePolicyRequest(
    bool ResetDesktop = true,
    bool ResetLockScreen = true,
    bool ResetScreenLockTimeout = true
);

public record DevicePolicyStatusDto(
    Guid DeviceId,
    string Hostname,
    string OperatingSystem,
    string? DepartmentName,
    Guid? EffectiveWallpaperRuleId,
    Guid? EffectiveWallpaperTemplateId,
    string? EffectiveWallpaperTemplateName,
    Guid? EffectiveScreenLockRuleId,
    Guid? EffectiveScreenLockTemplateId,
    string? EffectiveScreenLockTemplateName,
    int? ConfiguredInactivityTimeoutSecs,
    int? ConfiguredMonitorTimeoutAcMinutes,
    int? ConfiguredMonitorTimeoutDcMinutes,
    WallpaperApplyStatus DesktopStatus,
    WallpaperApplyStatus LockScreenStatus,
    ScreenLockApplyStatus ScreenLockStatus,
    string? DetectedOsEdition,
    int? AppliedInactivityTimeoutSecs,
    int? AppliedMonitorTimeoutAcMinutes,
    int? AppliedMonitorTimeoutDcMinutes,
    string? DesktopErrorMessage,
    string? LockScreenErrorMessage,
    string? ScreenLockErrorMessage,
    bool PolicyConflictDetected,
    string? ConflictDetails,
    DateTime? LastCheckedAtUtc,
    DateTime? LastAppliedAtUtc,
    int AttemptCount,
    bool IsOnline = false,
    string? OsBuild = null,
    string? AgentVersion = null,
    DateTime? LastHeartbeatUtc = null,
    ConfigurationTargetType? EffectiveRuleTargetType = null,
    string? ExpectedVersionHash = null,
    string? AppliedVersionHash = null,
    bool IsOutOfSync = false,
    bool IsOverriddenByResetRule = false,
    DateTime? ScheduledAtUtc = null,
    string? DesktopReason = null,
    string? LockScreenReason = null,
    string? ScreenLockReason = null
);

public record PagedDevicePolicyStatusResult(
    List<DevicePolicyStatusDto> Data,
    int Total,
    int Page,
    int PageSize
);

public record DepartmentLookupDto(Guid Id, string Name, string Code);

// Agent Contracts
public record AgentEffectiveWallpaperConfig(
    Guid RuleId,
    Guid? TemplateId,
    string? VersionHash,
    WallpaperStyle WallpaperStyle,
    string? DesktopDownloadPath,
    string? DesktopSha256Hash,
    bool ApplyLockScreen,
    string? LockScreenDownloadPath,
    string? LockScreenSha256Hash,
    bool ResetDesktop,
    bool ResetLockScreen
);

public record AgentEffectiveScreenLockConfig(
    Guid RuleId,
    Guid? TemplateId,
    string? VersionHash,
    int InactivityTimeoutSecs,
    int? MonitorTimeoutAcMinutes,
    int? MonitorTimeoutDcMinutes,
    bool ResetScreenLockTimeout
);

public record AgentEffectivePolicyResponse(
    AgentEffectiveWallpaperConfig? Wallpaper,
    AgentEffectiveScreenLockConfig? ScreenLock
);

public record AgentWallpaperStatusReportRequest(
    Guid? EffectiveWallpaperRuleId,
    Guid? EffectiveWallpaperTemplateId,
    string? WallpaperVersionHash,
    Guid? EffectiveScreenLockRuleId,
    Guid? EffectiveScreenLockTemplateId,
    string? ScreenLockVersionHash,
    WallpaperApplyStatus DesktopStatus,
    WallpaperApplyStatus LockScreenStatus,
    ScreenLockApplyStatus ScreenLockStatus,
    string? DetectedOsEdition,
    int? AppliedInactivityTimeoutSecs,
    int? AppliedMonitorTimeoutAcMinutes,
    int? AppliedMonitorTimeoutDcMinutes,
    string? DesktopErrorMessage,
    string? LockScreenErrorMessage,
    string? ScreenLockErrorMessage,
    bool PolicyConflictDetected,
    string? ConflictDetails
);

public record WallpaperStatusBroadcastDto(
    Guid TenantId,
    Guid DeviceId,
    string Hostname,
    WallpaperApplyStatus DesktopStatus,
    WallpaperApplyStatus LockScreenStatus,
    ScreenLockApplyStatus ScreenLockStatus,
    string? DetectedOsEdition,
    bool PolicyConflictDetected,
    string? ConflictDetails,
    DateTime? LastCheckedAtUtc,
    DateTime? LastAppliedAtUtc
);
