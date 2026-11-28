using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using OmniAsset.Application.Common;
using OmniAsset.Application.Services;
using OmniAsset.Infrastructure.Data;
using OmniAsset.Infrastructure.Security;
using OmniAsset.Infrastructure.Services;

namespace OmniAsset.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=OmniAssetDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                sqlOptions.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
            });
        });

        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());

        // Tenant Context & Security
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAssetWorkflowNotifier, SmtpAssetWorkflowNotifier>();

        // Application Services
        services.AddScoped<ITenantService, TenantService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IEmployeeService, EmployeeService>();
        services.AddScoped<IChangeApprovalService, ChangeApprovalService>();
        services.AddScoped<IAssetService, AssetService>();
        services.AddScoped<DeviceAndMonitoringServices>();
        services.AddScoped<IDeviceService>(p => p.GetRequiredService<DeviceAndMonitoringServices>());
        services.AddScoped<IEnrollmentService>(p => p.GetRequiredService<DeviceAndMonitoringServices>());
        services.AddScoped<IHeartbeatService>(p => p.GetRequiredService<DeviceAndMonitoringServices>());
        services.AddScoped<DashboardAndLocationServices>();
        services.AddScoped<ILocationService>(p => p.GetRequiredService<DashboardAndLocationServices>());
        services.AddScoped<IDashboardService>(p => p.GetRequiredService<DashboardAndLocationServices>());

        // JWT Authentication Configuration
        var secret = configuration["Jwt:SecretKey"] ?? "OmniAssetSuperSecureDefaultSecretKey2026_Minimum32CharsLongRequiredForHmacSha256!";
        var key = Encoding.UTF8.GetBytes(secret);

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(key),
                ValidateIssuer = true,
                ValidIssuer = configuration["Jwt:Issuer"] ?? "OmniAsset",
                ValidateAudience = true,
                ValidAudience = configuration["Jwt:Audience"] ?? "OmniAssetClient",
                ClockSkew = TimeSpan.Zero
            };

            // SignalR token parsing from query string
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];
                    var path = context.HttpContext.Request.Path;
                    if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                    {
                        context.Token = accessToken;
                    }
                    return Task.CompletedTask;
                }
            };
        });

        services.AddAuthorization(options =>
        {
            options.AddPolicy("PlatformAdminOnly", policy => policy.RequireClaim("is_platform_admin", "true"));
            options.AddPolicy("TenantUser", policy => policy.RequireClaim("tenant_id"));
        });

        return services;
    }
}
