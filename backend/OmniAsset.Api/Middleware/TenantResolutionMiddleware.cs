using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Data;

namespace OmniAsset.Api.Middleware;

public class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantResolutionMiddleware> _logger;

    public TenantResolutionMiddleware(RequestDelegate next, ILogger<TenantResolutionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext, AppDbContext db)
    {
        var user = context.User;

        if (user.Identity?.IsAuthenticated == true)
        {
            var isPlatformAdmin = user.HasClaim("is_platform_admin", "true");
            var userIdStr = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                         ?? user.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
            var email = user.FindFirst(ClaimTypes.Email)?.Value
                     ?? user.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Email)?.Value
                     ?? string.Empty;

            Guid.TryParse(userIdStr, out var userId);

            var tenantIdStr = user.FindFirst("tenant_id")?.Value;
            if (Guid.TryParse(tenantIdStr, out var tenantId))
            {
                // Verify tenant exists and is Active
                var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId);
                if (tenant == null)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(new { error = "Associated tenant does not exist." });
                    return;
                }

                if (tenant.Status != TenantStatus.Active)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new { error = $"Tenant account is {tenant.Status}. Access denied." });
                    return;
                }

                tenantContext.SetTenant(tenant.Id, tenant.TenantKey);

                var roleStr = user.FindFirst(ClaimTypes.Role)?.Value;
                Enum.TryParse<TenantRole>(roleStr, out var role);

                tenantContext.SetUser(userId, email, isPlatformAdmin, role);
            }
            else if (isPlatformAdmin)
            {
                tenantContext.SetUser(userId, email, true);
            }
        }

        await _next(context);
    }
}
