using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.DTOs;

public record LoginRequest(string Email, string Password, string? TenantKey);

public record LoginResponse(
    string AccessToken,
    string RefreshToken,
    DateTime ExpiresAt,
    UserDto User,
    TenantSummaryDto? ActiveTenant,
    List<TenantSummaryDto> AvailableTenants
);

public record PlatformLoginRequest(string Email, string Password);

public record PlatformLoginResponse(
    string AccessToken,
    string RefreshToken,
    DateTime ExpiresAt,
    string Email,
    string FullName,
    PlatformRole Role
);

public record RefreshTokenRequest(string AccessToken, string RefreshToken);

public record UserDto(
    Guid Id,
    string Email,
    string FullName,
    string? PhoneNumber,
    TenantRole? Role
);

public record TenantSummaryDto(
    Guid Id,
    string TenantKey,
    string Name,
    string DisplayName,
    TenantStatus Status,
    TenantRole Role
);

public record CreateTenantRequest(
    string TenantKey,
    string Name,
    string DisplayName,
    string AdminEmail,
    string AdminFullName,
    string AdminPassword,
    string? LogoUrl = null,
    string? PrimaryDomain = null,
    string TimeZone = "UTC",
    string Locale = "en-US",
    string AssetTagPrefix = "ASSET",
    int HeartbeatIntervalSeconds = 60
);

public record UpdateTenantRequest(
    string DisplayName,
    string? LogoUrl,
    string? PrimaryDomain,
    string TimeZone,
    string Locale,
    TenantStatus Status,
    string? Name = null,
    FeatureSettingsDto? Features = null
);

public record TenantDetailDto(
    Guid Id,
    string TenantKey,
    string Name,
    string DisplayName,
    TenantStatus Status,
    string? LogoUrl,
    string? PrimaryDomain,
    string TimeZone,
    string Locale,
    DateTime CreatedAtUtc,
    TenantSettingsDto Settings,
    FeatureSettingsDto Features,
    int TotalDevices,
    int TotalAssets,
    int TotalEmployees
);

public record TenantSettingsDto(
    string AssetTagPrefix,
    string AssetIdRegexPattern,
    bool EnforceHostnameNormalization,
    int HeartbeatIntervalSeconds,
    int LocationPollingIntervalMinutes,
    int DataRetentionDays,
    bool AllowIpGeolocationFallback,
    bool NotifyOnDeviceOffline,
    string PrimaryContactEmail
);

public record FeatureSettingsDto(
    bool EnableEndpointMonitoring,
    bool EnableLocationTracking,
    bool EnableEmployeeDirectory,
    bool EnableCsvExport,
    bool EnableSignalRLiveUpdates
);

public record UpdateTenantSettingsRequest(
    string AssetTagPrefix,
    string AssetIdRegexPattern,
    bool EnforceHostnameNormalization,
    int HeartbeatIntervalSeconds,
    int LocationPollingIntervalMinutes,
    int DataRetentionDays,
    bool AllowIpGeolocationFallback,
    bool NotifyOnDeviceOffline,
    string PrimaryContactEmail
);

public record TenantQueryParameters(
    string? Search = null,
    TenantStatus? Status = null,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    bool SortDescending = false
);

public record PagedResult<T>(
    List<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages
);

public record AssignTenantAdminRequest(
    string Email,
    string FullName,
    string Password,
    TenantRole Role = TenantRole.TenantAdmin
);

public record AddTenantTeamMemberRequest(
    string Email,
    string FullName,
    string Password,
    TenantRole Role
);

public record TenantUserDto(
    Guid Id,
    string Email,
    string FullName,
    TenantRole Role,
    bool IsActive,
    DateTime JoinedAtUtc
);
