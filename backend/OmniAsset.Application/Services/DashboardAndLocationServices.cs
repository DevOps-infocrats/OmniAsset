using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface ILocationService
{
    Task<List<DeviceLocationDto>> GetDeviceLocationHistoryAsync(Guid deviceId, int limit);
    Task<List<DeviceLocationDto>> GetLatestTenantDeviceLocationsAsync();
}

public interface IDashboardService
{
    Task<DashboardStatsDto> GetTenantDashboardStatsAsync();
    Task<object> GetPlatformDashboardStatsAsync();
    Task<List<AuditLogDto>> GetTenantAuditLogsAsync(int page, int pageSize);
}

public class DashboardAndLocationServices : ILocationService, IDashboardService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IAuditService _auditService;

    public DashboardAndLocationServices(IAppDbContext db, ITenantContext tenantContext, IAuditService auditService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _auditService = auditService;
    }

    private Guid RequireTenantId() =>
        _tenantContext.CurrentTenantId ?? throw new TenantIsolationException("Tenant context is required.");

    public async Task<List<DeviceLocationDto>> GetDeviceLocationHistoryAsync(Guid deviceId, int limit)
    {
        var tenantId = RequireTenantId();

        var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId);
        if (device == null)
            throw new NotFoundException(nameof(Device), deviceId);

        var locations = await _db.DeviceLocations
            .Where(l => l.DeviceId == deviceId && l.TenantId == tenantId)
            .OrderByDescending(l => l.TimestampUtc)
            .Take(Math.Min(100, Math.Max(1, limit)))
            .ToListAsync();

        // Privacy Audit: Viewing historical device location is an audited event
        await _auditService.LogTenantActivityAsync("ViewDeviceLocationHistory", nameof(Device), deviceId.ToString());

        return locations.Select(l => new DeviceLocationDto(
            l.Id, l.DeviceId, l.TimestampUtc, l.ReceivedAtUtc, l.Latitude, l.Longitude,
            l.AccuracyMeters, l.Provider, l.IsApproximate, l.City, l.Country
        )).ToList();
    }

    public async Task<List<DeviceLocationDto>> GetLatestTenantDeviceLocationsAsync()
    {
        var tenantId = RequireTenantId();

        // Get the single latest location for each active device in the tenant
        var latestLocations = await _db.DeviceLocations
            .Where(l => l.TenantId == tenantId)
            .GroupBy(l => l.DeviceId)
            .Select(g => g.OrderByDescending(x => x.TimestampUtc).FirstOrDefault()!)
            .ToListAsync();

        return latestLocations.Where(l => l != null).Select(l => new DeviceLocationDto(
            l.Id, l.DeviceId, l.TimestampUtc, l.ReceivedAtUtc, l.Latitude, l.Longitude,
            l.AccuracyMeters, l.Provider, l.IsApproximate, l.City, l.Country
        )).ToList();
    }

    public async Task<DashboardStatsDto> GetTenantDashboardStatsAsync()
    {
        var tenantId = RequireTenantId();

        var assets = await _db.Assets.Where(a => a.TenantId == tenantId).ToListAsync();
        var devices = await _db.Devices.Where(d => d.TenantId == tenantId).ToListAsync();
        var employeeCount = await _db.Employees.CountAsync(e => e.TenantId == tenantId);

        // Calculate dynamic online/offline based on last heartbeat (< 3 mins = online, > 3 mins = offline)
        var now = DateTime.UtcNow;
        int onlineCount = 0;
        int offlineCount = 0;
        int revokedCount = 0;

        foreach (var d in devices)
        {
            if (d.IsRevoked)
            {
                revokedCount++;
            }
            else if (d.LastHeartbeatUtc.HasValue && (now - d.LastHeartbeatUtc.Value).TotalMinutes <= 3)
            {
                onlineCount++;
            }
            else
            {
                offlineCount++;
            }
        }

        var recentAudits = await _db.AuditLogs
            .Where(a => a.TenantId == tenantId)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(10)
            .ToListAsync();

        var activities = recentAudits.Select(a => new RecentActivityDto(
            a.Id,
            a.Action,
            $"{a.Action} on {a.EntityName} ({a.EntityId})",
            a.UserEmail,
            a.CreatedAtUtc
        )).ToList();

        return new DashboardStatsDto(
            TotalAssets: assets.Count,
            AssignedAssets: assets.Count(a => a.Status == AssetStatus.Assigned),
            InStockAssets: assets.Count(a => a.Status == AssetStatus.InStock),
            MaintenanceAssets: assets.Count(a => a.Status == AssetStatus.InMaintenance),
            TotalDevices: devices.Count,
            OnlineDevices: onlineCount,
            OfflineDevices: offlineCount,
            RevokedDevices: revokedCount,
            TotalEmployees: employeeCount,
            RecentActivities: activities
        );
    }

    public async Task<object> GetPlatformDashboardStatsAsync()
    {
        var totalTenants = await _db.Tenants.CountAsync();
        var activeTenants = await _db.Tenants.CountAsync(t => t.Status == TenantStatus.Active);
        var suspendedTenants = await _db.Tenants.CountAsync(t => t.Status == TenantStatus.Suspended);
        var totalDevicesAcrossPlatform = await _db.Devices.CountAsync();
        var totalAssetsAcrossPlatform = await _db.Assets.CountAsync();

        var recentPlatformAudits = await _db.PlatformAuditLogs
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(15)
            .ToListAsync();

        return new
        {
            TotalTenants = totalTenants,
            ActiveTenants = activeTenants,
            SuspendedTenants = suspendedTenants,
            TotalDevices = totalDevicesAcrossPlatform,
            TotalAssets = totalAssetsAcrossPlatform,
            RecentPlatformAudits = recentPlatformAudits
        };
    }

    public async Task<List<AuditLogDto>> GetTenantAuditLogsAsync(int page, int pageSize)
    {
        var tenantId = RequireTenantId();
        var logs = await _db.AuditLogs
            .Where(a => a.TenantId == tenantId)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return logs.Select(l => new AuditLogDto(
            l.Id, l.UserId, l.UserEmail, l.Action, l.EntityName, l.EntityId,
            l.OldValues, l.NewValues, l.IpAddress, l.CreatedAtUtc
        )).ToList();
    }
}
