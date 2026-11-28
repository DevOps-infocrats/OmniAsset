namespace OmniAsset.Domain.Enums;

public enum TenantStatus
{
    Pending = 0,
    Active = 1,
    Suspended = 2,
    Deactivated = 3
}

public enum PlatformRole
{
    PlatformOwner = 1,
    PlatformAdmin = 2,
    SupportOperator = 3
}

public enum TenantRole
{
    TenantAdmin = 1,
    ItManager = 2,
    ItSupport = 3,
    Director = 4,
    Hr = 5,
    Auditor = 6,
    Viewer = 7,
    ItExecutive = 8
}

public enum AssetStatus
{
    InStock = 1,
    Assigned = 2,
    InMaintenance = 3,
    Retired = 4,
    Lost = 5,
    Disposed = 6
}

public enum AssetCondition
{
    New = 1,
    Good = 2,
    Fair = 3,
    Poor = 4,
    Damaged = 5
}

public enum DeviceStatus
{
    NeverSeen = 0,
    Online = 1,
    Offline = 2,
    EnrollmentPending = 3,
    Revoked = 4,
    Error = 5
}

public enum EnrollmentStatus
{
    Pending = 1,
    Enrolled = 2,
    Expired = 3,
    Revoked = 4
}

public enum LocationProvider
{
    WindowsLocationApi = 1,
    IpGeolocationFallback = 2,
    Manual = 3
}

public enum EmploymentStatus
{
    Active = 1,
    OnLeave = 2,
    Resigned = 3,
    Terminated = 4
}
