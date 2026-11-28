using OmniAsset.Application.Common;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Infrastructure.Security;

public class TenantContext : ITenantContext
{
    public Guid? CurrentTenantId { get; private set; }
    public string? CurrentTenantKey { get; private set; }
    public Guid? CurrentUserId { get; private set; }
    public string? CurrentUserEmail { get; private set; }
    public bool IsPlatformAdmin { get; private set; }
    public TenantRole? CurrentTenantRole { get; private set; }

    public void SetTenant(Guid tenantId, string? tenantKey = null)
    {
        CurrentTenantId = tenantId;
        CurrentTenantKey = tenantKey;
    }

    public void SetUser(Guid userId, string email, bool isPlatformAdmin, TenantRole? tenantRole = null)
    {
        CurrentUserId = userId;
        CurrentUserEmail = email;
        IsPlatformAdmin = isPlatformAdmin;
        CurrentTenantRole = tenantRole;
    }
}
