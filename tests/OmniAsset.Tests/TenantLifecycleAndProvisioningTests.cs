using FluentAssertions;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Security;
using OmniAsset.Infrastructure.Services;
using OmniAsset.Tests.TestHelpers;
using Xunit;

namespace OmniAsset.Tests;

public class TenantLifecycleAndProvisioningTests
{
    [Fact]
    public async Task Dynamic_TenantProvisioning_Initializes_Tenant_And_Admin_Without_Code_Change()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Dynamic_TenantProvisioning_Initializes_Tenant_And_Admin_Without_Code_Change));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);
        var jwt = new JwtTokenService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var authService = new AuthService(db, hasher, jwt, context, audit);

        var request = new CreateTenantRequest(
            TenantKey: "infocrats-solutions",
            Name: "Infocrats Solutions Inc",
            DisplayName: "Infocrats Global",
            AdminEmail: "itadmin@infocrats.example.com",
            AdminFullName: "Chief System Admin",
            AdminPassword: "SuperSecurePassword2026!",
            LogoUrl: "https://infocrats.example.com/logo.png",
            PrimaryDomain: "infocrats.example.com",
            TimeZone: "America/New_York",
            Locale: "en-US",
            AssetTagPrefix: "INFOC",
            HeartbeatIntervalSeconds: 30
        );

        var tenant = await tenantService.CreateTenantAsync(request);

        tenant.Should().NotBeNull();
        tenant.TenantKey.Should().Be("infocrats-solutions");
        tenant.DisplayName.Should().Be("Infocrats Global");
        tenant.Status.Should().Be(TenantStatus.Active);
        tenant.Settings.AssetTagPrefix.Should().Be("INFOC");
        tenant.Settings.HeartbeatIntervalSeconds.Should().Be(30);

        // Verify the newly provisioned tenant administrator can authenticate immediately
        var loginResponse = await authService.LoginAsync(new LoginRequest("itadmin@infocrats.example.com", "SuperSecurePassword2026!", "infocrats-solutions"));
        loginResponse.Should().NotBeNull();
        loginResponse.AccessToken.Should().NotBeNullOrWhiteSpace();
        loginResponse.ActiveTenant.Should().NotBeNull();
        loginResponse.ActiveTenant!.TenantKey.Should().Be("infocrats-solutions");
        loginResponse.ActiveTenant.Role.Should().Be(TenantRole.TenantAdmin);
    }

    [Fact]
    public async Task Duplicate_TenantKey_IsRejected_WithConflictException()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Duplicate_TenantKey_IsRejected_WithConflictException));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);

        var request1 = new CreateTenantRequest(
            TenantKey: "beckhaul-logistics",
            Name: "Beckhaul Logistics",
            DisplayName: "Beckhaul",
            AdminEmail: "admin@beckhaul.com",
            AdminFullName: "Admin 1",
            AdminPassword: "Password123!"
        );

        await tenantService.CreateTenantAsync(request1);

        var requestDuplicate = new CreateTenantRequest(
            TenantKey: "beckhaul-logistics",
            Name: "Beckhaul Duplicate Company",
            DisplayName: "Beckhaul 2",
            AdminEmail: "admin2@beckhaul.com",
            AdminFullName: "Admin 2",
            AdminPassword: "Password123!"
        );

        var act = async () => await tenantService.CreateTenantAsync(requestDuplicate);
        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("*already taken*");
    }

    [Fact]
    public async Task Suspended_Tenant_Users_Are_Denied_Authentication()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Suspended_Tenant_Users_Are_Denied_Authentication));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);
        var jwt = new JwtTokenService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var authService = new AuthService(db, hasher, jwt, context, audit);

        var request = new CreateTenantRequest(
            TenantKey: "suspended-corp",
            Name: "Suspended Corp",
            DisplayName: "Suspended Corp",
            AdminEmail: "admin@suspended.com",
            AdminFullName: "Admin",
            AdminPassword: "Password123!"
        );

        var created = await tenantService.CreateTenantAsync(request);

        // Suspend the tenant
        await tenantService.SetTenantStatusAsync(created.Id, TenantStatus.Suspended);

        // Login attempt must fail
        var act = async () => await authService.LoginAsync(new LoginRequest("admin@suspended.com", "Password123!", "suspended-corp"));
        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*no active tenant memberships*");
    }
}
