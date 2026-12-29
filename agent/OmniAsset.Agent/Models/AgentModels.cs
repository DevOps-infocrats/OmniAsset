namespace OmniAsset.Agent.Models;

public record SystemInventory(
    string Hostname,
    string OperatingSystem,
    string OsVersion,
    string OsBuild,
    string Architecture,
    string CpuName,
    int CpuCores,
    int LogicalProcessors,
    long TotalRamBytes,
    double TotalRamGb,
    double DiskCapacityGb,
    double DiskFreeSpaceGb,
    IReadOnlyList<DriveInventory> Drives,
    IReadOnlyList<MemoryModuleInventory> MemoryModules,
    string PrimaryIpAddress,
    string MacAddress,
    string SystemSerialNumber,
    string? BiosVersion,
    string AgentVersion,
    DateTime BootTimeUtc
);

public class AgentCredentials
{
    public string ServerUrl { get; set; } = string.Empty;
    public Guid DeviceId { get; set; }
    public Guid TenantId { get; set; }
    public string DeviceSecret { get; set; } = string.Empty;
    public int HeartbeatIntervalSeconds { get; set; } = 60;
    public int LocationIntervalMinutes { get; set; } = 5;
    public bool LocationReportingEnabled { get; set; } = true;
    public bool AllowIpGeolocationFallback { get; set; } = true;
    public DateTime EnrolledAtUtc { get; set; } = DateTime.UtcNow;
}

public record AgentHeartbeatPayload(
    DateTime TimestampUtc,
    double CpuUsagePercent,
    double RamUsagePercent,
    double DiskUsagePercent,
    string ActiveIpAddress,
    long UptimeSeconds,
    LocationSample? Location,
    SystemInventory? Inventory = null
);

public record LocationSample(
    DateTime TimestampUtc,
    double Latitude,
    double Longitude,
    double? AccuracyMeters,
    int Provider,
    string? City = null,
    string? Country = null
);

public record AgentEnrollmentPayload(
    string EnrollmentToken,
    string Hostname,
    string OperatingSystem,
    string OsVersion,
    string OsBuild,
    string Architecture,
    string CpuName,
    int CpuCores,
    int LogicalProcessors,
    long TotalRamBytes,
    double DiskCapacityGb,
    double DiskFreeSpaceGb,
    IReadOnlyList<DriveInventory> Drives,
    IReadOnlyList<MemoryModuleInventory> MemoryModules,
    string PrimaryIpAddress,
    string MacAddress,
    string SystemSerialNumber,
    string? BiosVersion,
    string AgentVersion
);

public record DriveInventory(
    string DriveLetter,
    long TotalBytes,
    long FreeBytes,
    string FileSystem
);

public record MemoryModuleInventory(
    long CapacityBytes,
    int? SpeedMhz,
    string? Manufacturer,
    string? PartNumber,
    string? DeviceLocator
);

public record EnrollmentResult(
    Guid DeviceId,
    Guid TenantId,
    string DeviceSecret,
    int HeartbeatIntervalSeconds,
    int LocationIntervalMinutes,
    bool LocationReportingEnabled,
    bool AllowIpGeolocationFallback = true
);

public record HeartbeatResult(
    bool Success,
    string Message,
    int NextHeartbeatIntervalSeconds,
    bool RequireFullInventoryScan,
    int NextLocationIntervalMinutes = 5,
    bool LocationReportingEnabled = true,
    bool AllowIpGeolocationFallback = true
);

public enum WallpaperStyleOption
{
    Fill = 1,
    Fit = 2,
    Stretch = 3,
    Center = 4,
    Span = 5
}

public enum WallpaperApplyStatusCode
{
    NotConfigured = 0,
    Pending = 1,
    Downloaded = 2,
    Applied = 3,
    Failed = 4,
    Unsupported = 5,
    ConflictDetected = 6,
    Reset = 7
}

public enum ScreenLockApplyStatusCode
{
    NotConfigured = 0,
    Pending = 1,
    Applied = 2,
    Failed = 3,
    ConflictDetected = 4,
    Reset = 5
}

public record EffectiveWallpaperPolicyDto(
    Guid RuleId,
    Guid? TemplateId,
    string? VersionHash,
    WallpaperStyleOption WallpaperStyle,
    string? DesktopDownloadPath,
    string? DesktopSha256Hash,
    bool ApplyLockScreen,
    string? LockScreenDownloadPath,
    string? LockScreenSha256Hash,
    bool ResetDesktop,
    bool ResetLockScreen
);

public record EffectiveScreenLockPolicyDto(
    Guid RuleId,
    Guid? TemplateId,
    string? VersionHash,
    int InactivityTimeoutSecs,
    int? MonitorTimeoutAcMinutes,
    int? MonitorTimeoutDcMinutes,
    bool ResetScreenLockTimeout
);

public record EffectivePolicyResponseDto(
    EffectiveWallpaperPolicyDto? Wallpaper,
    EffectiveScreenLockPolicyDto? ScreenLock
);

public record ActiveWallpaperState(
    string? VersionHash,
    Guid? TemplateId,
    string? DesktopImagePath,
    string? DesktopSha256,
    WallpaperStyleOption WallpaperStyle,
    bool ResetDesktop,
    DateTime UpdatedAtUtc,
    string? LockScreenImagePath = null,
    string? LockScreenSha256 = null,
    bool UseDesktopImageForLockScreen = false,
    bool ResetLockScreen = false,
    bool ApplyLockScreenInUserSession = false
);

public record BaselineSystemPolicyState(
    int? OriginalInactivityTimeoutSecs,
    bool HadInactivityTimeoutValue,
    DateTime CapturedAtUtc
);

public record WallpaperStatusReportPayload(
    Guid? EffectiveWallpaperRuleId,
    Guid? EffectiveWallpaperTemplateId,
    string? WallpaperVersionHash,
    Guid? EffectiveScreenLockRuleId,
    Guid? EffectiveScreenLockTemplateId,
    string? ScreenLockVersionHash,
    WallpaperApplyStatusCode DesktopStatus,
    WallpaperApplyStatusCode LockScreenStatus,
    ScreenLockApplyStatusCode ScreenLockStatus,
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

public record AgentAutoEnrollPayload(
    string OrgEnrollmentKey,
    string Hostname,
    string OperatingSystem,
    string OsVersion,
    string OsBuild,
    string Architecture,
    string CpuName,
    int CpuCores,
    int LogicalProcessors,
    long TotalRamBytes,
    double DiskCapacityGb,
    double DiskFreeSpaceGb,
    string PrimaryIpAddress,
    string MacAddress,
    string SystemSerialNumber,
    string? BiosVersion,
    string AgentVersion,
    IReadOnlyList<DriveInventory> Drives,
    IReadOnlyList<MemoryModuleInventory> MemoryModules,
    string? EmployeeName = null,
    string? EmployeeEmail = null,
    string? EmployeeId = null,
    string? Department = null,
    string? OfficeLocation = null,
    string? AssetTag = null,
    string? Notes = null
);

public record AgentAutoEnrollResult(
    Guid DeviceId,
    Guid TenantId,
    string DeviceSecret,
    string Status,
    int HeartbeatIntervalSeconds,
    int LocationIntervalMinutes,
    bool LocationReportingEnabled,
    bool AllowIpGeolocationFallback = true
);
