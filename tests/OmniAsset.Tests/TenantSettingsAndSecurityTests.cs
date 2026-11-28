using FluentAssertions;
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

public class TenantSettingsAndSecurityTests
{
    [Fact]
    public async Task TenantSettings_CanBeRetrieved_AndUpdated_ByTenantAdmin()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(TenantSettings_CanBeRetrieved_AndUpdated_ByTenantAdmin));
        var audit = new AuditService(db, context);
        var tenantService = new TenantService(db, hasher, audit, context);

        var tenantId = Guid.NewGuid();
        var tenant = new Tenant
        {
            Id = tenantId,
            TenantKey = "vollters-energy",
            Name = "Vollters Energy Corp",
            DisplayName = "Vollters",
            Status = TenantStatus.Active
        };
        var settings = new TenantSettings
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AssetTagPrefix = "VOLT",
            AssetIdRegexPattern = @"^[A-Z0-9\-_/]+$",
            EnforceHostnameNormalization = true,
            HeartbeatIntervalSeconds = 60,
            LocationPollingIntervalMinutes = 30,
            DataRetentionDays = 90,
            AllowIpGeolocationFallback = true,
            NotifyOnDeviceOffline = true,
            PrimaryContactEmail = "ops@vollters.example.com"
        };
        db.Tenants.Add(tenant);
        db.TenantSettings.Add(settings);
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "admin@vollters.example.com", false, TenantRole.TenantAdmin);

        // Retrieve settings
        var current = await tenantService.GetTenantSettingsAsync(tenantId);
        current.Should().NotBeNull();
        current.AssetTagPrefix.Should().Be("VOLT");
        current.HeartbeatIntervalSeconds.Should().Be(60);

        // Update settings
        var updateRequest = new UpdateTenantSettingsRequest(
            AssetTagPrefix: "VOLT-NEW",
            AssetIdRegexPattern: @"^[A-Za-z0-9\-_/]+$",
            EnforceHostnameNormalization: true,
            HeartbeatIntervalSeconds: 30,
            LocationPollingIntervalMinutes: 15,
            DataRetentionDays: 180,
            AllowIpGeolocationFallback: false,
            NotifyOnDeviceOffline: true,
            PrimaryContactEmail: "security@vollters.example.com"
        );

        var updated = await tenantService.UpdateTenantSettingsAsync(tenantId, updateRequest);
        updated.Should().NotBeNull();
        updated.AssetTagPrefix.Should().Be("VOLT-NEW");
        updated.HeartbeatIntervalSeconds.Should().Be(30);
        updated.LocationPollingIntervalMinutes.Should().Be(15);
        updated.DataRetentionDays.Should().Be(180);
        updated.AllowIpGeolocationFallback.Should().BeFalse();
        updated.PrimaryContactEmail.Should().Be("security@vollters.example.com");
    }

    [Fact]
    public async Task Invalid_TenantKey_Or_Password_Rejects_Login()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Invalid_TenantKey_Or_Password_Rejects_Login));
        var audit = new AuditService(db, context);
        var jwt = new JwtTokenService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var authService = new AuthService(db, hasher, jwt, context, audit);

        var tenantId = Guid.NewGuid();
        var tenant = new Tenant
        {
            Id = tenantId,
            TenantKey = "corsis-network",
            Name = "Corsis Network",
            DisplayName = "Corsis",
            Status = TenantStatus.Active
        };
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin@corsis.network",
            FullName = "Corsis Admin",
            PasswordHash = hasher.HashPassword("CorrectPassword123!"),
            IsActive = true
        };
        var membership = new TenantUserMembership
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = user.Id,
            Role = TenantRole.TenantAdmin,
            IsActive = true
        };

        db.Tenants.Add(tenant);
        db.Users.Add(user);
        db.TenantUserMemberships.Add(membership);
        await db.SaveChangesAsync();

        // 1. User attempts login with a Tenant Key they are not a member of
        var actWrongTenant = async () => await authService.LoginAsync(new LoginRequest("admin@corsis.network", "CorrectPassword123!", "non-existent-tenant"));
        await actWrongTenant.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*not a member of tenant*");

        // 2. Wrong Password
        var actWrongPassword = async () => await authService.LoginAsync(new LoginRequest("admin@corsis.network", "WrongPassword!", "corsis-network"));
        await actWrongPassword.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*Invalid email or password*");

        // 3. Inactive User
        user.IsActive = false;
        await db.SaveChangesAsync();

        var actInactiveUser = async () => await authService.LoginAsync(new LoginRequest("admin@corsis.network", "CorrectPassword123!", "corsis-network"));
        await actInactiveUser.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*Invalid email or password*");
    }
}
