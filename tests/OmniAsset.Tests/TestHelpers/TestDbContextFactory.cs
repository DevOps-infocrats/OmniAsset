using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OmniAsset.Application.Common;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Data;
using OmniAsset.Infrastructure.Security;

namespace OmniAsset.Tests.TestHelpers;

public class TestTenantContext : ITenantContext
{
    public Guid? CurrentTenantId { get; set; }
    public string? CurrentTenantKey { get; set; }
    public Guid? CurrentUserId { get; set; }
    public string? CurrentUserEmail { get; set; }
    public bool IsPlatformAdmin { get; set; }
    public TenantRole? CurrentTenantRole { get; set; }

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

public static class TestDbContextFactory
{
    public static (AppDbContext Db, TestTenantContext TenantContext, IPasswordHasher Hasher) CreateInMemory(string dbName)
    {
        var tenantContext = new TestTenantContext();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: dbName)
            .Options;

        var db = new AppDbContext(options, tenantContext);
        var hasher = new PasswordHasher();

        return (db, tenantContext, hasher);
    }

    public static IConfiguration CreateTestJwtConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = "TestSuiteOnly_JwtSecretKey_Minimum32CharsLong_2026!",
                ["Jwt:Issuer"] = "OmniAsset",
                ["Jwt:Audience"] = "OmniAssetClient"
            })
            .Build();
}
