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
