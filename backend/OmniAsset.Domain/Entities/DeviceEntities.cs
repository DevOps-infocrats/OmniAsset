using OmniAsset.Domain.Common;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Domain.Entities;

public class Device : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }

    public Guid? AssetId { get; set; }
    public Asset? Asset { get; set; }

    public string Hostname { get; set; } = string.Empty;
    public string OperatingSystem { get; set; } = string.Empty;
    public string OsVersion { get; set; } = string.Empty;
    public string OsBuild { get; set; } = string.Empty;
    public string Architecture { get; set; } = "x64";

    public string CpuName { get; set; } = string.Empty;
    public int CpuCores { get; set; }
    public int LogicalProcessors { get; set; }

    public long TotalRamBytes { get; set; }
    public double TotalRamGb { get; set; }
    public double DiskCapacityGb { get; set; }
    public double DiskFreeSpaceGb { get; set; }
    public string? DriveInventoryJson { get; set; }
    public string? MemoryModuleInventoryJson { get; set; }

    public string PrimaryIpAddress { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public string SystemSerialNumber { get; set; } = string.Empty;
    public string? BiosVersion { get; set; }
    public string AgentVersion { get; set; } = "1.1.0";

    public DeviceStatus Status { get; set; } = DeviceStatus.Online;
    public DateTime? LastHeartbeatUtc { get; set; }
    public DateTime? LastScanUtc { get; set; }
    public DateTime? BootTimeUtc { get; set; }

    public bool IsRevoked { get; set; }
    public DateTime? RevokedAtUtc { get; set; }

    // Optional install-time user / assignment details
    public string? AssignedEmployeeName { get; set; }
    public string? AssignedEmployeeEmail { get; set; }
    public string? AssignedEmployeeId { get; set; }
    public string? Department { get; set; }
    public string? OfficeLocation { get; set; }
    public string? AssetTag { get; set; }
    public string? InstallNotes { get; set; }

    // Navigations
    public DeviceCredential? Credential { get; set; }
    public ICollection<DeviceHeartbeat> Heartbeats { get; set; } = new List<DeviceHeartbeat>();
    public ICollection<DeviceLocation> Locations { get; set; } = new List<DeviceLocation>();
}

public class DeviceEnrollment : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }

    public Guid? AssetId { get; set; }
    public Asset? Asset { get; set; }

    public string EnrollmentToken { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Pending;

    public Guid CreatedByUserId { get; set; }
    public DateTime? UsedAtUtc { get; set; }
    public Guid? EnrolledDeviceId { get; set; }
    public Device? EnrolledDevice { get; set; }
}

public class DeviceCredential : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }

    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;

    public string SecretHash { get; set; } = string.Empty;
    public string Salt { get; set; } = string.Empty;
    public DateTime? LastUsedAtUtc { get; set; }
    public bool IsRevoked { get; set; }
}

public class DeviceHeartbeat : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }

    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;

    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public double CpuUsagePercent { get; set; }
    public double RamUsagePercent { get; set; }
    public double DiskUsagePercent { get; set; }
    public string ActiveIpAddress { get; set; } = string.Empty;
    public long UptimeSeconds { get; set; }
    public DeviceStatus Status { get; set; } = DeviceStatus.Online;
}

public class DeviceLocation : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }

    public Guid DeviceId { get; set; }
    public Device Device { get; set; } = null!;

    public DateTime TimestampUtc { get; set; }
    public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double? AccuracyMeters { get; set; }
    public LocationProvider Provider { get; set; } = LocationProvider.IpGeolocationFallback;
    public bool IsApproximate { get; set; } = true;
    public string? IpAddress { get; set; }
    public string? City { get; set; }
    public string? Country { get; set; }
}

public class AuditLog : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }

    public Guid? UserId { get; set; }
    public string UserEmail { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string EntityName { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
}
