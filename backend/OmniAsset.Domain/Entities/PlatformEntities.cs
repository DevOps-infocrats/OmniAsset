using OmniAsset.Domain.Common;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Domain.Entities;

public class Tenant : BaseEntity
{
    public string TenantKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public TenantStatus Status { get; set; } = TenantStatus.Active;
    public string? LogoUrl { get; set; }
    public string? PrimaryDomain { get; set; }
    public string TimeZone { get; set; } = "UTC";
    public string Locale { get; set; } = "en-US";
    public string? DedicatedConnectionString { get; set; }

    // Navigation properties
    public TenantSettings Settings { get; set; } = null!;
    public FeatureSettings Features { get; set; } = null!;
    public TenantSubscription? Subscription { get; set; }
    public ICollection<TenantUserMembership> Memberships { get; set; } = new List<TenantUserMembership>();
}

public class TenantSettings : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public string AssetTagPrefix { get; set; } = "ASSET";
    public string AssetIdRegexPattern { get; set; } = @"^[A-Za-z0-9\-_/]{3,30}$";
    public bool EnforceHostnameNormalization { get; set; } = true;
    public int HeartbeatIntervalSeconds { get; set; } = 60;
    public int LocationPollingIntervalMinutes { get; set; } = 5;
    public int DataRetentionDays { get; set; } = 90;
    public bool AllowIpGeolocationFallback { get; set; } = true;
    public bool NotifyOnDeviceOffline { get; set; } = true;
    public string PrimaryContactEmail { get; set; } = string.Empty;

    // Reusable Zero-Token Org Enrollment Key
    public string? OrgEnrollmentKeyHash { get; set; }
    public string? OrgEnrollmentKeyProtected { get; set; }
    public string? OrgEnrollmentKeyPrefix { get; set; }
    public bool OrgEnrollmentKeyEnabled { get; set; } = true;
    public DateTime? OrgEnrollmentKeyExpiresAtUtc { get; set; }
    public bool AutoApproveOrgEnrollments { get; set; } = true;
    public int? OrgEnrollmentKeyMaxDevices { get; set; }
}

public class FeatureSettings : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public bool EnableEndpointMonitoring { get; set; } = true;
    public bool EnableLocationTracking { get; set; } = true;
    public bool EnableEmployeeDirectory { get; set; } = true;
    public bool EnableCsvExport { get; set; } = true;
    public bool EnableSignalRLiveUpdates { get; set; } = true;
}

public class PlatformUser : BaseEntity
{
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public PlatformRole Role { get; set; } = PlatformRole.PlatformAdmin;
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginUtc { get; set; }
}

public class PlatformAuditLog : BaseEntity
{
    public Guid? PlatformUserId { get; set; }
    public string PlatformUserEmail { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public Guid? TargetTenantId { get; set; }
    public string? TargetTenantKey { get; set; }
    public string Details { get; set; } = string.Empty;
    public string? IpAddress { get; set; }
}

public class LicensePlan : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public int MaxDevices { get; set; } = 100;
    public int MaxAssets { get; set; } = 200;
    public int MaxUsers { get; set; } = 25;
    public bool IsActive { get; set; } = true;
}

public class TenantSubscription : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public Guid LicensePlanId { get; set; }
    public LicensePlan LicensePlan { get; set; } = null!;

    public DateTime ValidUntilUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public int CurrentDeviceCount { get; set; }
    public int CurrentAssetCount { get; set; }
    public int CurrentUserCount { get; set; }
}
