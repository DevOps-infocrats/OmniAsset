using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using OmniAsset.Api.Controllers;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Data;
using OmniAsset.Infrastructure.Security;
using OmniAsset.Tests.TestHelpers;
using Xunit;

namespace OmniAsset.Tests;

public class OrgZeroTokenEnrollmentTests
{
    private sealed class FakeAuditService : IAuditService
    {
        public Task LogTenantActivityAsync(string action, string entityName, string? entityId, object? oldValues = null, object? newValues = null)
            => Task.CompletedTask;

        public Task LogPlatformActivityAsync(string action, Guid? targetTenantId, string details)
            => Task.CompletedTask;
    }

    private static (Tenant Tenant, TenantSettings Settings) SeedTenant(AppDbContext db, string key = "acme")
    {
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            TenantKey = key,
            Name = $"{key} Corp",
            DisplayName = key.ToUpperInvariant(),
            Status = TenantStatus.Active
        };
        var settings = new TenantSettings
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            PrimaryContactEmail = $"admin@{key}.test",
            AutoApproveOrgEnrollments = true,
            OrgEnrollmentKeyEnabled = true
        };
        var features = new FeatureSettings
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            EnableLocationTracking = true
        };
        db.Tenants.Add(tenant);
        db.TenantSettings.Add(settings);
        db.FeatureSettings.Add(features);
        db.SaveChanges();
        return (tenant, settings);
    }

    private static AgentAutoEnrollRequest BuildRequest(string orgKey, string hostname = "DESKTOP-0CFVHLG", string serial = "SN-998877") => new(
        OrgEnrollmentKey: orgKey,
        Hostname: hostname,
        OperatingSystem: "Windows 11 Pro",
        OsVersion: "10.0.26100",
        OsBuild: "26100",
        Architecture: "x64",
        CpuName: "Intel Core i7",
        CpuCores: 8,
        LogicalProcessors: 16,
        TotalRamBytes: 16L * 1024 * 1024 * 1024,
        DiskCapacityGb: 512,
        DiskFreeSpaceGb: 250,
        PrimaryIpAddress: "192.168.1.50",
        MacAddress: "AA-BB-CC-DD-EE-FF",
        SystemSerialNumber: serial,
        BiosVersion: "1.0",
        AgentVersion: "1.1.0"
    );

    [Fact]
    public async Task AutoEnroll_SucceedsWithoutAssetOrEmployee_AndReRunUpdatesExistingDevice()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(AutoEnroll_SucceedsWithoutAssetOrEmployee_AndReRunUpdatesExistingDevice));
        var (tenant, _) = SeedTenant(db);
        ctx.SetTenant(tenant.Id, tenant.TenantKey);
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var orgSvc = new OrgEnrollmentService(db, ctx, new FakeAuditService(), new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider()));
        var rawKey = await orgSvc.EnsureAndGetOrgKeyForPackagingAsync();

        var first = await orgSvc.AutoEnrollAsync(BuildRequest(rawKey, "PC-1", "SERIAL-123"));
        first.TenantId.Should().Be(tenant.Id);
        first.Status.Should().Be("Active");
        first.DeviceSecret.Should().NotBeNullOrWhiteSpace();

        // Re-run on same serial updates existing device instead of duplicating
        var second = await orgSvc.AutoEnrollAsync(BuildRequest(rawKey, "PC-1-RENAMED", "SERIAL-123"));
        second.DeviceId.Should().Be(first.DeviceId);
        db.Devices.Count(d => d.TenantId == tenant.Id).Should().Be(1);
    }

    [Fact]
    public async Task AutoEnroll_RejectsInvalidDisabledExpiredOrRotatedKeys_AndPreservesExistingDeviceHeartbeat()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(AutoEnroll_RejectsInvalidDisabledExpiredOrRotatedKeys_AndPreservesExistingDeviceHeartbeat));
        var (tenant, _) = SeedTenant(db);
        ctx.SetTenant(tenant.Id, tenant.TenantKey);
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var orgSvc = new OrgEnrollmentService(db, ctx, new FakeAuditService(), new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider()));
        var monitoringSvc = new DeviceAndMonitoringServices(db, ctx, new FakeAuditService());

        var oldKey = await orgSvc.EnsureAndGetOrgKeyForPackagingAsync();
        var enrolled = await orgSvc.AutoEnrollAsync(BuildRequest(oldKey, "PC-KEEP", "SN-KEEP"));

        // Rotate key
        await orgSvc.RotateOrgKeyAsync();
        var rotatedAct = async () => await orgSvc.AutoEnrollAsync(BuildRequest(oldKey, "PC-NEW", "SN-NEW"));
        await rotatedAct.Should().ThrowAsync<UnauthorizedException>();

        // Already-enrolled device still sends heartbeats cleanly
        var hb = await monitoringSvc.ProcessHeartbeatAsync(
            enrolled.DeviceId,
            enrolled.DeviceSecret,
            new AgentHeartbeatRequest(DateTime.UtcNow, 15, 40, 50, "192.168.1.50", 120, null),
            "192.168.1.50");
        hb.Success.Should().BeTrue();

        // Disable new key -> rejected
        var newKey = await orgSvc.EnsureAndGetOrgKeyForPackagingAsync();
        await orgSvc.UpdateOrgKeySettingsAsync(new UpdateOrgEnrollmentKeySettingsRequest(Enabled: false, AutoApprove: true));
        var disabledAct = async () => await orgSvc.AutoEnrollAsync(BuildRequest(newKey, "PC-NEW2", "SN-NEW2"));
        await disabledAct.Should().ThrowAsync<UnauthorizedException>();

        // Expired key -> rejected
        await orgSvc.UpdateOrgKeySettingsAsync(new UpdateOrgEnrollmentKeySettingsRequest(Enabled: true, AutoApprove: true, ExpiresAtUtc: DateTime.UtcNow.AddMinutes(-5)));
        var expiredAct = async () => await orgSvc.AutoEnrollAsync(BuildRequest(newKey, "PC-NEW3", "SN-NEW3"));
        await expiredAct.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task AutoApproveFalse_SetsPendingApproval_UntilApproved()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(AutoApproveFalse_SetsPendingApproval_UntilApproved));
        var (tenant, _) = SeedTenant(db);
        ctx.SetTenant(tenant.Id, tenant.TenantKey);
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var orgSvc = new OrgEnrollmentService(db, ctx, new FakeAuditService(), new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider()));
        await orgSvc.UpdateOrgKeySettingsAsync(new UpdateOrgEnrollmentKeySettingsRequest(Enabled: true, AutoApprove: false));
        var key = await orgSvc.EnsureAndGetOrgKeyForPackagingAsync();

        var res = await orgSvc.AutoEnrollAsync(BuildRequest(key, "PC-PEND", "SN-PEND"));
        res.Status.Should().Be("PendingApproval");
        var dev = await db.Devices.FindAsync(res.DeviceId);
        dev!.Status.Should().Be(DeviceStatus.EnrollmentPending);

        await orgSvc.ApproveDeviceAsync(res.DeviceId);
        dev = await db.Devices.FindAsync(res.DeviceId);
        dev!.Status.Should().Be(DeviceStatus.Offline);
    }

    [Fact]
    public async Task OrgKey_RbacAndTenantIsolation_Enforced()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(OrgKey_RbacAndTenantIsolation_Enforced));
        var (tenantA, _) = SeedTenant(db, "tenant-a");
        var (tenantB, _) = SeedTenant(db, "tenant-b");

        ctx.SetTenant(tenantA.Id, tenantA.TenantKey);
        ctx.SetUser(Guid.NewGuid(), "admin@a.test", false, TenantRole.TenantAdmin);
        var orgSvc = new OrgEnrollmentService(db, ctx, new FakeAuditService(), new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider()));
        var keyA = await orgSvc.EnsureAndGetOrgKeyForPackagingAsync();

        // Viewer gets forbidden
        ctx.SetUser(Guid.NewGuid(), "viewer@a.test", false, TenantRole.Viewer);
        var viewerAct = async () => await orgSvc.RotateOrgKeyAsync();
        await viewerAct.Should().ThrowAsync<TenantIsolationException>();

        // Tenant A's key enrolls only into Tenant A, never Tenant B
        var enrolled = await orgSvc.AutoEnrollAsync(BuildRequest(keyA, "PC-A", "SN-A"));
        enrolled.TenantId.Should().Be(tenantA.Id);
        enrolled.TenantId.Should().NotBe(tenantB.Id);
    }

    [Fact]
    public void ResolvePackagingServerUrl_PrefersPublicServerUrl_ThenNonLoopbackHost_ThenDevLanIp()
    {
        // 1. Explicit PublicServerUrl wins
        var cfg1 = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AgentPackaging:PublicServerUrl"] = "https://itam.company.com/" })
            .Build();
        var res1 = DeviceEnrollmentController.ResolvePackagingServerUrl(cfg1, "http", "localhost:5117", isDevelopment: true, out var lb1, () => "192.168.1.50");
        res1.Should().Be("https://itam.company.com");
        lb1.Should().BeFalse();

        // 2. Non-loopback request host wins when PublicServerUrl is empty
        var emptyCfg = new ConfigurationBuilder().Build();
        var res2 = DeviceEnrollmentController.ResolvePackagingServerUrl(emptyCfg, "http", "10.0.0.25:5117", isDevelopment: true, out var lb2, () => "192.168.1.50");
        res2.Should().Be("http://10.0.0.25:5117");
        lb2.Should().BeFalse();

        // 3. Dev LAN IPv4 fallback when request host is localhost
        var res3 = DeviceEnrollmentController.ResolvePackagingServerUrl(emptyCfg, "http", "localhost:5117", isDevelopment: true, out var lb3, () => "192.168.1.50");
        res3.Should().Be("http://192.168.1.50:5117");
        lb3.Should().BeFalse();

        // 4. Production keeps loopback flag if no PublicServerUrl and request is localhost
        var res4 = DeviceEnrollmentController.ResolvePackagingServerUrl(emptyCfg, "https", "localhost:7076", isDevelopment: false, out var lb4, () => "192.168.1.50");
        res4.Should().Be("https://localhost:7076");
        lb4.Should().BeTrue();
    }
}
