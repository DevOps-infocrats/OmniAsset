using Microsoft.EntityFrameworkCore;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Common;

public interface ITenantContext
{
    Guid? CurrentTenantId { get; }
    string? CurrentTenantKey { get; }
    Guid? CurrentUserId { get; }
    string? CurrentUserEmail { get; }
    bool IsPlatformAdmin { get; }
    TenantRole? CurrentTenantRole { get; }

    void SetTenant(Guid tenantId, string? tenantKey = null);
    void SetUser(Guid userId, string email, bool isPlatformAdmin, TenantRole? tenantRole = null);
}

public interface IAppDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<TenantSettings> TenantSettings { get; }
    DbSet<FeatureSettings> FeatureSettings { get; }
    DbSet<PlatformUser> PlatformUsers { get; }
    DbSet<PlatformAuditLog> PlatformAuditLogs { get; }
    DbSet<LicensePlan> LicensePlans { get; }
    DbSet<TenantSubscription> TenantSubscriptions { get; }

    DbSet<User> Users { get; }
    DbSet<TenantUserMembership> TenantUserMemberships { get; }
    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<Department> Departments { get; }
    DbSet<Project> Projects { get; }
    DbSet<Employee> Employees { get; }
    DbSet<ChangeApprovalRequest> ChangeApprovalRequests { get; }

    DbSet<Asset> Assets { get; }
    DbSet<AssetAssignmentHistory> AssetAssignmentHistories { get; }

    DbSet<Device> Devices { get; }
    DbSet<DeviceEnrollment> DeviceEnrollments { get; }
    DbSet<DeviceCredential> DeviceCredentials { get; }
    DbSet<DeviceHeartbeat> DeviceHeartbeats { get; }
    DbSet<DeviceLocation> DeviceLocations { get; }
    DbSet<AuditLog> AuditLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IPasswordHasher
{
    string HashPassword(string password);
    bool VerifyPassword(string password, string passwordHash);
}

public interface IJwtTokenService
{
    string GenerateAccessToken(User user, Guid tenantId, TenantRole role);
    string GeneratePlatformAccessToken(PlatformUser user);
    string GenerateRefreshToken();
}

public interface IAuditService
{
    Task LogTenantActivityAsync(string action, string entityName, string? entityId, object? oldValues = null, object? newValues = null);
    Task LogPlatformActivityAsync(string action, Guid? targetTenantId, string details);
}

public interface IAssetWorkflowNotifier
{
    Task SendAssignmentConfirmationAsync(string recipient, string employeeName, string assetTag, string assetDescription, string token);
    Task SendReturnFormAsync(string recipient, string employeeName, string assetTag, string assetDescription, string token);
    Task SendReturnReportReceivedAsync(string recipient, string employeeName, string assetTag, string condition, string? remarks);
    Task SendReturnReportedToAdministratorAsync(string recipient, string employeeName, string assetTag, string condition, string? remarks);
    Task SendReturnCompletedAsync(string recipient, string employeeName, string assetTag, string condition, string? remarks);
}
