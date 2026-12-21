using System.IO.Compression;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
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

        // 5. Production ignores stale localhost PublicServerUrl and uses real incoming request host
        var staleLocalCfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AgentPackaging:PublicServerUrl"] = "http://localhost:5117" })
            .Build();
        var res5 = DeviceEnrollmentController.ResolvePackagingServerUrl(staleLocalCfg, "https", "itam.company.com", isDevelopment: false, out var lb5, () => "192.168.1.50");
        res5.Should().Be("https://itam.company.com");
        lb5.Should().BeFalse();

        // 6. Production upgrades non-loopback http:// domain to https:// when X-Forwarded-Proto was not forwarded
        var res6 = DeviceEnrollmentController.ResolvePackagingServerUrl(emptyCfg, "http", "omniasset.ilync.in", isDevelopment: false, out var lb6, () => "192.168.0.49");
        res6.Should().Be("https://omniasset.ilync.in");
        lb6.Should().BeFalse();
    }

    private sealed class FakeWebHostEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "OmniAsset.Api";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public async Task DownloadAgentZip_IncludesRequiredEntriesAndScripts_AndFailsIfScriptMissing()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OmniAssetZipTest_" + Guid.NewGuid().ToString("N"));
        var publishDir = Path.Combine(tempRoot, "publish");
        var scriptsDir = Path.Combine(tempRoot, "scripts");
        Directory.CreateDirectory(publishDir);
        Directory.CreateDirectory(scriptsDir);

        try
        {
            await File.WriteAllBytesAsync(Path.Combine(publishDir, "OmniAsset.Agent.exe"), new byte[2048]);
            await File.WriteAllBytesAsync(Path.Combine(publishDir, "OmniAsset.WallpaperHelper.exe"), new byte[2048]);
            await File.WriteAllBytesAsync(Path.Combine(publishDir, "OmniAsset.Agent.pdb"), new byte[128]);
            await File.WriteAllTextAsync(Path.Combine(scriptsDir, "install-agent.ps1"), "Write-Host 'ok'");
            await File.WriteAllTextAsync(Path.Combine(scriptsDir, "uninstall-agent.ps1"), "Write-Host 'uninstall'");

            var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(DownloadAgentZip_IncludesRequiredEntriesAndScripts_AndFailsIfScriptMissing));
            var (tenant, _) = SeedTenant(db);
            ctx.SetTenant(tenant.Id, tenant.TenantKey);
            ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

            var orgSvc = new OrgEnrollmentService(db, ctx, new FakeAuditService(), new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider()));
            var monitoringSvc = new DeviceAndMonitoringServices(db, ctx, new FakeAuditService());

            var cfg = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AgentArtifacts:Directory"] = publishDir,
                    ["AgentArtifacts:ScriptsDirectory"] = scriptsDir,
                    ["AgentPackaging:PublicServerUrl"] = "https://itam.example.com"
                })
                .Build();

            var controller = new DeviceEnrollmentController(
                monitoringSvc,
                orgSvc,
                new FakeWebHostEnvironment(tempRoot),
                cfg,
                NullLogger<DeviceEnrollmentController>.Instance);

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Scheme = "https";
            httpContext.Request.Host = new HostString("itam.example.com");
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

            var result = await controller.DownloadAgentZip(CancellationToken.None) as FileStreamResult;
            result.Should().NotBeNull();
            result!.ContentType.Should().Be("application/zip");
            result.FileDownloadName.Should().Be("OmniAsset-Agent-win-x64.zip");
            httpContext.Response.Headers.CacheControl.ToString().Should().Be("no-store");

            using var archive = new ZipArchive(result.FileStream, ZipArchiveMode.Read);
            var entryNames = archive.Entries.Select(e => e.FullName).ToList();
            entryNames.Should().Contain("OmniAsset.Agent.exe");
            entryNames.Should().Contain("OmniAsset.WallpaperHelper.exe");
            entryNames.Should().Contain("appsettings.json");
            entryNames.Should().Contain("install.bat");
            entryNames.Should().Contain("scripts/install-agent.ps1");
            entryNames.Should().Contain("scripts/uninstall-agent.ps1");
            entryNames.Should().NotContain(n => n.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase));

            using var cfgReader = new StreamReader(archive.GetEntry("appsettings.json")!.Open());
            var cfgJson = await cfgReader.ReadToEndAsync();
            cfgJson.Should().Contain("https://itam.example.com");
            cfgJson.Should().Contain("\"AllowInsecureHttpInDev\": false");
            cfgJson.Should().Contain("OrgEnrollmentKey");
            cfgJson.Should().NotContain("SecretKey");

            using var batReader = new StreamReader(archive.GetEntry("install.bat")!.Open());
            var batText = await batReader.ReadToEndAsync();
            batText.Should().Contain(@"scripts\install-agent.ps1");
            batText.Should().Contain(@"PS_SCRIPT");

            // Missing scripts/install-agent.ps1 must fail loudly with HTTP 500
            File.Delete(Path.Combine(scriptsDir, "install-agent.ps1"));
            var failResult = await controller.DownloadAgentZip(CancellationToken.None) as ObjectResult;
            failResult.Should().NotBeNull();
            failResult!.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);

            // Restore script and verify X-Forwarded-Proto: https without PublicServerUrl produces https://omniasset.ilync.in
            await File.WriteAllTextAsync(Path.Combine(scriptsDir, "install-agent.ps1"), "Write-Host 'ok'");
            var proxyCfg = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AgentArtifacts:Directory"] = publishDir,
                    ["AgentArtifacts:ScriptsDirectory"] = scriptsDir
                })
                .Build();
            var proxyController = new DeviceEnrollmentController(
                monitoringSvc,
                orgSvc,
                new FakeWebHostEnvironment(tempRoot),
                proxyCfg,
                NullLogger<DeviceEnrollmentController>.Instance);
            var proxyHttp = new DefaultHttpContext();
            proxyHttp.Request.Scheme = "http";
            proxyHttp.Request.Host = new HostString("omniasset.ilync.in");
            proxyHttp.Request.Headers["X-Forwarded-Proto"] = "https";
            proxyController.ControllerContext = new ControllerContext { HttpContext = proxyHttp };

            var proxyZip = await proxyController.DownloadAgentZip(CancellationToken.None) as FileStreamResult;
            proxyZip.Should().NotBeNull();
            using var proxyArchive = new ZipArchive(proxyZip!.FileStream, ZipArchiveMode.Read);
            using var proxyReader = new StreamReader(proxyArchive.GetEntry("appsettings.json")!.Open());
            var proxyJson = await proxyReader.ReadToEndAsync();
            proxyJson.Should().Contain("https://omniasset.ilync.in");
            proxyJson.Should().Contain("\"AllowInsecureHttpInDev\": false");
            proxyJson.Should().NotContain("192.168.0.49");
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
