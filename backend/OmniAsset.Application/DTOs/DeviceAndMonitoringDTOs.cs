using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.DTOs;

public record DeviceDto(
    Guid Id,
    Guid? AssetId,
    string? AssetTag,
    string Hostname,
    string OperatingSystem,
    string OsVersion,
    string OsBuild,
    string Architecture,
    string CpuName,
    int CpuCores,
    double TotalRamGb,
    double DiskCapacityGb,
    double DiskFreeSpaceGb,
    string PrimaryIpAddress,
    string MacAddress,
    string SystemSerialNumber,
    string AgentVersion,
    DeviceStatus Status,
    DateTime? LastHeartbeatUtc,
    DateTime? BootTimeUtc,
    bool IsRevoked,
    string? AssignedEmployeeName,
    string? AssignedEmployeeEmail = null,
    string[]? AssignedEmployeeEmails = null,
    string? AssignedEmployeeId = null,
    string? Department = null,
    string? OfficeLocation = null,
    string? InstallNotes = null
);

public record DeviceDetailDto(
    Guid Id,
    Guid? AssetId,
    string? AssetTag,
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
    string PrimaryIpAddress,
    string MacAddress,
    string SystemSerialNumber,
    string? BiosVersion,
    string AgentVersion,
    DeviceStatus Status,
    DateTime? LastHeartbeatUtc,
    DateTime? LastScanUtc,
    DateTime? BootTimeUtc,
    bool IsRevoked,
    DeviceLocationDto? LatestLocation,
    List<DeviceHeartbeatDto> RecentHeartbeats,
    List<DeviceDriveDto> Drives,
    List<DeviceMemoryModuleDto> MemoryModules,
    string? AssignedEmployeeName = null,
    string? AssignedEmployeeEmail = null,
    string[]? AssignedEmployeeEmails = null,
    string? AssignedEmployeeId = null,
    string? Department = null,
    string? OfficeLocation = null,
    string? InstallNotes = null
);

public record DeviceDriveDto(
    string DriveLetter,
    long TotalBytes,
    long FreeBytes,
    string FileSystem
);

public record DeviceMemoryModuleDto(
    long CapacityBytes,
    int? SpeedMhz,
    string? Manufacturer,
    string? PartNumber,
    string? DeviceLocator
);

public record DeviceHeartbeatDto(
    DateTime TimestampUtc,
    double CpuUsagePercent,
    double RamUsagePercent,
    double DiskUsagePercent,
    string ActiveIpAddress,
    long UptimeSeconds,
    DeviceStatus Status
);

public record DeviceLocationDto(
    Guid Id,
    Guid DeviceId,
    DateTime TimestampUtc,
    DateTime ReceivedAtUtc,
    double Latitude,
    double Longitude,
    double? AccuracyMeters,
    LocationProvider Provider,
    bool IsApproximate,
    string? City,
    string? Country
);

public record CreateEnrollmentInvitationRequest(
    Guid? AssetId,
    int ExpirationHours = 48
);

public record EnrollmentInvitationDto(
    Guid Id,
    string EnrollmentToken,
    Guid? AssetId,
    string? AssetTag,
    DateTime ExpiresAtUtc,
    EnrollmentStatus Status,
    string EnrollmentCliCommand
);

public record EmployeeRegistrationDetails(
    string EmployeeCode,
    string FullName,
    string OfficialEmail,
    string MobileNumber,
    string? AssetId = null
);

public record TokenValidationResponse(
    bool IsValid,
    Guid? TenantId,
    string? TenantName,
    string? TenantDisplayName,
    string? TenantKey,
    string? ExpectedAssetTag,
    string? ErrorMessage
);

public record AuthorizedCompanyDto(
    Guid Id,
    string TenantKey,
    string Name,
    string DisplayName
);

public record AgentEnrollmentRequest(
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
    string PrimaryIpAddress,
    string MacAddress,
    string SystemSerialNumber,
    string? BiosVersion,
    string AgentVersion,
    EmployeeRegistrationDetails? EmployeeDetails = null,
    List<DeviceDriveDto>? Drives = null,
    List<DeviceMemoryModuleDto>? MemoryModules = null
);

public record AgentEnrollmentResponse(
    Guid DeviceId,
    Guid TenantId,
    string DeviceSecret,
    int HeartbeatIntervalSeconds,
    int LocationIntervalMinutes,
    bool LocationReportingEnabled,
    string? RegisteredEmployeeName = null,
    string? RegisteredEmployeeCode = null,
    string? BoundAssetTag = null,
    bool AllowIpGeolocationFallback = true
);

public record AgentHeartbeatRequest(
    DateTime TimestampUtc,
    double CpuUsagePercent,
    double RamUsagePercent,
    double DiskUsagePercent,
    string ActiveIpAddress,
    long UptimeSeconds,
    AgentLocationSample? Location,
    AgentInventoryUpdate? Inventory = null
);

public record AgentInventoryUpdate(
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
    DateTime BootTimeUtc,
    List<DeviceDriveDto>? Drives,
    List<DeviceMemoryModuleDto>? MemoryModules
);

public record AgentLocationSample(
    DateTime TimestampUtc,
    double Latitude,
    double Longitude,
    double? AccuracyMeters,
    LocationProvider Provider,
    string? City = null,
    string? Country = null
);

public record AgentHeartbeatResponse(
    bool Success,
    string Message,
    int NextHeartbeatIntervalSeconds,
    bool RequireFullInventoryScan,
    int NextLocationIntervalMinutes = 5,
    bool LocationReportingEnabled = true,
    bool AllowIpGeolocationFallback = true
);

public record DashboardStatsDto(
    int TotalAssets,
    int AssignedAssets,
    int InStockAssets,
    int MaintenanceAssets,
    int TotalDevices,
    int OnlineDevices,
    int OfflineDevices,
    int RevokedDevices,
    int TotalEmployees,
    List<RecentActivityDto> RecentActivities
);

public record RecentActivityDto(
    Guid Id,
    string Action,
    string Description,
    string UserEmail,
    DateTime TimestampUtc
);

public record AuditLogDto(
    Guid Id,
    Guid? UserId,
    string UserEmail,
    string Action,
    string EntityName,
    string? EntityId,
    string? OldValues,
    string? NewValues,
    string? IpAddress,
    DateTime TimestampUtc
);

public record OrgEnrollmentKeyStatusDto(
    bool HasKey,
    bool Enabled,
    string? KeyPrefix,
    DateTime? ExpiresAtUtc,
    bool AutoApprove,
    int? MaxDevices,
    int EnrolledCount
);

public record UpdateOrgEnrollmentKeySettingsRequest(
    bool Enabled,
    bool AutoApprove,
    DateTime? ExpiresAtUtc = null,
    int? MaxDevices = null
);

public record AgentAutoEnrollRequest(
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
    List<DeviceDriveDto>? Drives = null,
    List<DeviceMemoryModuleDto>? MemoryModules = null,
    string? AssetTag = null,
    string? EmployeeCode = null,
    string? EmployeeName = null,
    string? EmployeeEmail = null,
    string? EmployeeId = null,
    string? Department = null,
    string? OfficeLocation = null,
    string? Notes = null
);

public record AgentAutoEnrollResponse(
    Guid DeviceId,
    Guid TenantId,
    string DeviceSecret,
    string Status,
    int HeartbeatIntervalSeconds,
    int LocationIntervalMinutes,
    bool LocationReportingEnabled,
    bool AllowIpGeolocationFallback = true
);
