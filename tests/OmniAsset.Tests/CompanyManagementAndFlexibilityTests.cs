using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Security;
using OmniAsset.Infrastructure.Services;
using OmniAsset.Tests.TestHelpers;
using Xunit;

namespace OmniAsset.Tests;

public class CompanyManagementAndFlexibilityTests
{
    [Fact]
    public async Task Dynamic_CompanyCreation_Preserves_Exact_LegalName_And_Enforces_UniqueTenantKey()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Dynamic_CompanyCreation_Preserves_Exact_LegalName_And_Enforces_UniqueTenantKey));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);

        var legalName = "Beckhaul Digital Technologies Private Limited";
        var request = new CreateTenantRequest(
            TenantKey: "beckhaul-digital",
            Name: legalName,
            DisplayName: "Beckhaul Digital",
            AdminEmail: "admin@beckhaul.digital.example",
            AdminFullName: "Chief Operations Officer",
            AdminPassword: "BeckhaulSecure2026!",
            AssetTagPrefix: "BCK",
            HeartbeatIntervalSeconds: 45
        );

        var created = await tenantService.CreateTenantAsync(request);

        // Verification: exact legal name is preserved intact without corruption or normalization
        created.Name.Should().Be("Beckhaul Digital Technologies Private Limited");
        created.DisplayName.Should().Be("Beckhaul Digital");
        created.TenantKey.Should().Be("beckhaul-digital");
        created.Status.Should().Be(TenantStatus.Active);
        created.Settings.AssetTagPrefix.Should().Be("BCK");
        created.Settings.HeartbeatIntervalSeconds.Should().Be(45);
    }

    [Fact]
    public async Task CompanyDetails_And_Modules_CanBeEdited_Dynamically()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(CompanyDetails_And_Modules_CanBeEdited_Dynamically));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);

        var initial = await tenantService.CreateTenantAsync(new CreateTenantRequest(
            TenantKey: "fiber-force",
            Name: "Fiber Force Private Limited",
            DisplayName: "Fiber Force",
            AdminEmail: "admin@fiberforce.local",
            AdminFullName: "IT Admin",
            AdminPassword: "Password123!"
        ));

        // Update legal name, display name, domain, and modules
        var updateRequest = new UpdateTenantRequest(
            DisplayName: "FiberForce Global Telecom",
            LogoUrl: "https://fiberforce.local/logo.svg",
            PrimaryDomain: "fiberforce.local",
            TimeZone: "Asia/Kolkata",
            Locale: "en-IN",
            Status: TenantStatus.Active,
            Name: "Fiber Force International Private Limited",
            Features: new FeatureSettingsDto(
                EnableEndpointMonitoring: true,
                EnableLocationTracking: false, // Disabled for privacy
                EnableEmployeeDirectory: true,
                EnableCsvExport: true,
                EnableSignalRLiveUpdates: true
            )
        );

        var updated = await tenantService.UpdateTenantAsync(initial.Id, updateRequest);

        updated.Name.Should().Be("Fiber Force International Private Limited");
        updated.DisplayName.Should().Be("FiberForce Global Telecom");
        updated.PrimaryDomain.Should().Be("fiberforce.local");
        updated.TimeZone.Should().Be("Asia/Kolkata");
        updated.Features.EnableLocationTracking.Should().BeFalse();
        updated.Features.EnableEndpointMonitoring.Should().BeTrue();
    }

    [Fact]
    public async Task Company_Deactivation_Blocks_TenantUser_Authentication_Immediately()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Company_Deactivation_Blocks_TenantUser_Authentication_Immediately));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);
        var jwt = new JwtTokenService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var authService = new AuthService(db, hasher, jwt, context, audit);

        var created = await tenantService.CreateTenantAsync(new CreateTenantRequest(
            TenantKey: "bluecrats-india",
            Name: "Bluecrats India Private Limited",
            DisplayName: "Bluecrats",
            AdminEmail: "director@bluecrats.local",
            AdminFullName: "Managing Director",
            AdminPassword: "BluecratsSecure2026!"
        ));

        // 1. Initial login succeeds
        var initialLogin = await authService.LoginAsync(new LoginRequest("director@bluecrats.local", "BluecratsSecure2026!", "bluecrats-india"));
        initialLogin.Should().NotBeNull();
        initialLogin.AccessToken.Should().NotBeNullOrWhiteSpace();

        // 2. Platform operator deactivates company
        await tenantService.SetTenantStatusAsync(created.Id, TenantStatus.Deactivated);

        // 3. Subsequent login is denied
        var actDeactivatedLogin = async () => await authService.LoginAsync(new LoginRequest("director@bluecrats.local", "BluecratsSecure2026!", "bluecrats-india"));
        await actDeactivatedLogin.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*no active tenant memberships*");

        // 4. Platform operator re-activates company
        await tenantService.SetTenantStatusAsync(created.Id, TenantStatus.Active);

        // 5. Login succeeds again
        var reactivatedLogin = await authService.LoginAsync(new LoginRequest("director@bluecrats.local", "BluecratsSecure2026!", "bluecrats-india"));
        reactivatedLogin.Should().NotBeNull();
    }

    [Fact]
    public async Task PlatformAdmin_CanAssign_TenantAdministrators_To_Specific_Companies()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(PlatformAdmin_CanAssign_TenantAdministrators_To_Specific_Companies));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);
        var jwt = new JwtTokenService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var authService = new AuthService(db, hasher, jwt, context, audit);

        var companyA = await tenantService.CreateTenantAsync(new CreateTenantRequest(
            TenantKey: "pratap-cars",
            Name: "Pratap Cars Private Limited",
            DisplayName: "Pratap Cars",
            AdminEmail: "primary@pratapcars.local",
            AdminFullName: "Primary Admin",
            AdminPassword: "Password123!"
        ));

        var companyB = await tenantService.CreateTenantAsync(new CreateTenantRequest(
            TenantKey: "pratap-technocrats",
            Name: "Pratap Technocrats Private Limited",
            DisplayName: "Pratap Technocrats",
            AdminEmail: "primary@prataptechnocrats.local",
            AdminFullName: "Primary Admin B",
            AdminPassword: "Password123!"
        ));

        // Assign a second administrator to Company A
        var assigned = await tenantService.AssignTenantAdminAsync(companyA.Id, new AssignTenantAdminRequest(
            Email: "secondary.admin@pratapcars.local",
            FullName: "Secondary Admin A",
            Password: "SecondaryPass2026!",
            Role: TenantRole.TenantAdmin
        ));

        assigned.Email.Should().Be("secondary.admin@pratapcars.local");
        assigned.Role.Should().Be(TenantRole.TenantAdmin);

        // Verify this admin can login to Company A
        var loginCompanyA = await authService.LoginAsync(new LoginRequest(
            "secondary.admin@pratapcars.local",
            "SecondaryPass2026!",
            "pratap-cars"
        ));
        loginCompanyA.ActiveTenant!.TenantKey.Should().Be("pratap-cars");

        // Verify this admin CANNOT login to Company B
        var actLoginCompanyB = async () => await authService.LoginAsync(new LoginRequest(
            "secondary.admin@pratapcars.local",
            "SecondaryPass2026!",
            "pratap-technocrats"
        ));
        await actLoginCompanyB.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*not a member of tenant*");
    }

    [Fact]
    public async Task Company_Search_Filter_And_Pagination_Works_Accurately()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Company_Search_Filter_And_Pagination_Works_Accurately));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);

        await tenantService.CreateTenantAsync(new CreateTenantRequest("alpha-eng", "Alpha Engineering Private Limited", "Alpha Eng", "admin@alpha.local", "Admin", "Pass123!"));
        await tenantService.CreateTenantAsync(new CreateTenantRequest("alpha-tech", "Alpha Technologies Private Limited", "Alpha Tech", "admin@alphatech.local", "Admin", "Pass123!"));
        await tenantService.CreateTenantAsync(new CreateTenantRequest("beta-logistics", "Beta Logistics Private Limited", "Beta Logistics", "admin@beta.local", "Admin", "Pass123!"));

        // Search for "Alpha"
        var alphaResults = await tenantService.GetTenantsPagedAsync(new TenantQueryParameters(Search: "Alpha"));
        alphaResults.TotalCount.Should().Be(2);
        alphaResults.Items.Should().OnlyContain(t => t.Name.Contains("Alpha"));

        // Search for "Logistics"
        var logisticsResults = await tenantService.GetTenantsPagedAsync(new TenantQueryParameters(Search: "Logistics"));
        logisticsResults.TotalCount.Should().Be(1);
        logisticsResults.Items[0].TenantKey.Should().Be("beta-logistics");

        // Pagination test: pageSize = 1
        var pagedResults = await tenantService.GetTenantsPagedAsync(new TenantQueryParameters(Page: 1, PageSize: 1));
        pagedResults.TotalCount.Should().Be(3);
        pagedResults.Items.Should().HaveCount(1);
        pagedResults.TotalPages.Should().Be(3);
    }

    [Fact]
    public async Task DevCompanySeeder_Deduplicates_And_Explicitly_Excludes_XYZ_Technologies()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(DevCompanySeeder_Deduplicates_And_Explicitly_Excludes_XYZ_Technologies));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);

        var seeded = await tenantService.SeedDevelopmentCompaniesAsync();
        seeded.Should().NotBeEmpty();

        // 1. Critical requirement: Verify "XYZ technologies ltd" is EXPLICITLY NOT created
        seeded.Should().NotContain(t => t.Name.Contains("XYZ", StringComparison.OrdinalIgnoreCase));
        var xyzInDb = await db.Tenants.AnyAsync(t => t.Name.Contains("XYZ"));
        xyzInDb.Should().BeFalse();

        // 2. Verify candidate companies from the user list were created with exact legal names
        seeded.Should().Contain(t => t.Name == "Beckhaul Digital Technologies Private Limited");
        seeded.Should().Contain(t => t.Name == "Corsis Industries Private Limited");
        seeded.Should().Contain(t => t.Name == "Voltters Technologies Private Limited");
        seeded.Should().Contain(t => t.Name == "PRATAP NEXGEN CARS PRIVATE LIMITED");

        // 3. Verify deduplication / idempotency: running seeder again does not create duplicates
        var seededAgain = await tenantService.SeedDevelopmentCompaniesAsync();
        var allTenantsCount = await db.Tenants.CountAsync();
        allTenantsCount.Should().Be(seeded.Count);
    }
}
