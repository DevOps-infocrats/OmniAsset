using System.Text.Json;
using OmniAsset.Application.Common;
using OmniAsset.Domain.Entities;
using OmniAsset.Infrastructure.Data;

namespace OmniAsset.Infrastructure.Services;

public class AuditService : IAuditService
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public AuditService(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    public async Task LogTenantActivityAsync(string action, string entityName, string? entityId, object? oldValues = null, object? newValues = null)
    {
        if (!_tenantContext.CurrentTenantId.HasValue) return;

        var log = new AuditLog
        {
            Id = Guid.NewGuid(),
            TenantId = _tenantContext.CurrentTenantId.Value,
            UserId = _tenantContext.CurrentUserId,
            UserEmail = _tenantContext.CurrentUserEmail ?? "system",
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            OldValues = oldValues == null ? null : JsonSerializer.Serialize(oldValues),
            NewValues = newValues == null ? null : JsonSerializer.Serialize(newValues),
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.AuditLogs.Add(log);
        await _db.SaveChangesAsync();
    }

    public async Task LogPlatformActivityAsync(string action, Guid? targetTenantId, string details)
    {
        var log = new PlatformAuditLog
        {
            Id = Guid.NewGuid(),
            PlatformUserId = _tenantContext.CurrentUserId,
            PlatformUserEmail = _tenantContext.CurrentUserEmail ?? "system",
            Action = action,
            TargetTenantId = targetTenantId,
            Details = details,
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.PlatformAuditLogs.Add(log);
        await _db.SaveChangesAsync();
    }
}
