using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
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
using OmniAsset.Infrastructure.Services;
using OmniAsset.Tests.TestHelpers;
using Xunit;

namespace OmniAsset.Tests;

public class WallpaperAndScreenLockTests : IDisposable
{
    private readonly string _tempRoot;

    public WallpaperAndScreenLockTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "OmniAssetWallpaperTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "OmniAsset.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class FakeAuditService : IAuditService
    {
        public Task LogTenantActivityAsync(string action, string entityName, string? entityId, object? oldValues = null, object? newValues = null)
            => Task.CompletedTask;

        public Task LogPlatformActivityAsync(string action, Guid? targetTenantId, string details)
            => Task.CompletedTask;
    }

    private LocalWallpaperStorageService CreateStorage(long maxBytes = 10 * 1024 * 1024)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WallpaperStorage:RootPath"] = _tempRoot,
                ["WallpaperStorage:MaxFileSizeBytes"] = maxBytes.ToString()
            })
            .Build();
        return new LocalWallpaperStorageService(config, new FakeHostEnvironment { ContentRootPath = _tempRoot });
    }

    private static byte[] CreateValidPngBytes(int width = 1920, int height = 1080)
    {
        var bytes = new byte[33];
        // PNG signature
        bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;
        bytes[4] = 0x0D; bytes[5] = 0x0A; bytes[6] = 0x1A; bytes[7] = 0x0A;
        // IHDR length = 13
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8, 4), 13);
        bytes[12] = (byte)'I'; bytes[13] = (byte)'H'; bytes[14] = (byte)'D'; bytes[15] = (byte)'R';
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        bytes[24] = 8; // bit depth
        bytes[25] = 2; // color type
        return bytes;
    }

    private static WallpaperModuleService CreateService(AppDbContext db, TestTenantContext ctx, IWallpaperStorageService storage)
        => new(db, ctx, storage, new FakeAuditService());

    [Fact]
    public async Task GlobalDefault_AppliesToExistingAndNewlyEnrolledDevices()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(GlobalDefault_AppliesToExistingAndNewlyEnrolledDevices));
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        ctx.SetTenant(tenantId, "acme");
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var existingDevice = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-01", OperatingSystem = "Windows 11 Enterprise" };
        db.Devices.Add(existingDevice);
        await db.SaveChangesAsync();

        var svc = CreateService(db, ctx, storage);
        await using var pngStream = new MemoryStream(CreateValidPngBytes());
        var wp = await svc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            Name: "Corp Default",
            Description: null,
            WallpaperStyle: WallpaperStyle.Fill,
            UseDesktopImageForLockScreen: true,
            ApplyToAllDevices: true,
            ScheduledAtUtc: null,
            DesktopFileName: "corp.png",
            DesktopContentType: "image/png",
            DesktopStream: pngStream));

        await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest(
            Name: "Default 5m Lock",
            Description: null,
            InactivityTimeoutSecs: 300,
            MonitorTimeoutAcMinutes: 10,
            MonitorTimeoutDcMinutes: 5,
            ApplyToAllDevices: true));

        // Existing device receives both defaults
        var effectiveExisting = await svc.GetEffectivePolicyForDeviceAsync(existingDevice);
        effectiveExisting.Should().NotBeNull();
        effectiveExisting!.Wallpaper!.TemplateId.Should().Be(wp.Id);
        effectiveExisting.ScreenLock!.InactivityTimeoutSecs.Should().Be(300);

        // Newly enrolled device added later automatically inherits both defaults
        var newDevice = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-NEW", OperatingSystem = "Windows 11 Pro" };
        db.Devices.Add(newDevice);
        await db.SaveChangesAsync();

        var effectiveNew = await svc.GetEffectivePolicyForDeviceAsync(newDevice);
        effectiveNew.Should().NotBeNull();
        effectiveNew!.Wallpaper!.TemplateId.Should().Be(wp.Id);
        effectiveNew.ScreenLock!.InactivityTimeoutSecs.Should().Be(300);
    }

    [Fact]
    public async Task Precedence_DeviceOverridesDepartmentOverridesTenantDefault_AndRemoveFallsBack()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(Precedence_DeviceOverridesDepartmentOverridesTenantDefault_AndRemoveFallsBack));
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        ctx.SetTenant(tenantId, "acme");
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var dept = new Department { Id = Guid.NewGuid(), TenantId = tenantId, Name = "Finance", Code = "FIN" };
        var emp = new Employee { Id = Guid.NewGuid(), TenantId = tenantId, EmployeeCode = "E1", FullName = "Alice", OfficialEmail = "alice@acme.test", DepartmentId = dept.Id };
        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "FIN-01", OperatingSystem = "Windows 11 Enterprise" };
        var asset = new Asset { Id = Guid.NewGuid(), TenantId = tenantId, AssetId = "A-1", NormalizedHostname = "fin-01", AssetType = "Laptop", EmployeeId = emp.Id, DeviceId = device.Id };
        device.AssetId = asset.Id;
        db.Departments.Add(dept);
        db.Employees.Add(emp);
        db.Devices.Add(device);
        db.Assets.Add(asset);
        await db.SaveChangesAsync();

        var svc = CreateService(db, ctx, storage);
        var slGlobal = await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest("Global 10m", null, 600, null, null, ApplyToAllDevices: true));
        var slDept = await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest("Finance 3m", null, 180, null, null, ApplyToAllDevices: false));
        var slDevice = await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest("Strict 1m", null, 60, null, null, ApplyToAllDevices: false));

        var deptRule = await svc.ApplyRuleAsync(new ApplyConfigurationRuleRequest(ConfigurationRuleType.ScreenLock, ConfigurationTargetType.Department, null, dept.Id, null, slDept.Id));
        var devRule = await svc.ApplyRuleAsync(new ApplyConfigurationRuleRequest(ConfigurationRuleType.ScreenLock, ConfigurationTargetType.IndividualDevice, device.Id, null, null, slDevice.Id));

        // 1. Individual device wins over department and global
        (await svc.GetEffectivePolicyForDeviceAsync(device))!.ScreenLock!.TemplateId.Should().Be(slDevice.Id);

        // 2. Remove device override -> falls back to department
        await svc.RemoveRuleAsync(devRule.Id);
        (await svc.GetEffectivePolicyForDeviceAsync(device))!.ScreenLock!.TemplateId.Should().Be(slDept.Id);

        // 3. Remove department override -> falls back to global default
        await svc.RemoveRuleAsync(deptRule.Id);
        (await svc.GetEffectivePolicyForDeviceAsync(device))!.ScreenLock!.TemplateId.Should().Be(slGlobal.Id);
    }

    [Fact]
    public async Task TenantIsolation_BlocksCrossTenantAccess()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(TenantIsolation_BlocksCrossTenantAccess));
        var storage = CreateStorage();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        ctx.SetTenant(tenantA, "tenant-a");
        ctx.SetUser(Guid.NewGuid(), "admin@a.test", false, TenantRole.TenantAdmin);
        var svc = CreateService(db, ctx, storage);
        await using var pngStream = new MemoryStream(CreateValidPngBytes());
        var tplA = await svc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "Tenant A WP", null, WallpaperStyle.Fill, false, false, null, "a.png", "image/png", pngStream));

        // Switch to Tenant B
        ctx.SetTenant(tenantB, "tenant-b");
        ctx.SetUser(Guid.NewGuid(), "admin@b.test", false, TenantRole.TenantAdmin);

        var listB = await svc.GetWallpaperTemplatesAsync();
        listB.Should().BeEmpty();

        var act = async () => await svc.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.AllTenantDevices, null, null, tplA.Id, null));
        await act.Should().ThrowAsync<TenantIsolationException>();
    }

    [Fact]
    public async Task Rbac_EnforcesReadOnlyForViewerAndBlocksLowPrivilegeRoles()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(Rbac_EnforcesReadOnlyForViewerAndBlocksLowPrivilegeRoles));
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        ctx.SetTenant(tenantId, "acme");
        var svc = CreateService(db, ctx, storage);

        // Viewer can read, cannot write
        ctx.SetUser(Guid.NewGuid(), "viewer@acme.test", false, TenantRole.Viewer);
        var templates = await svc.GetWallpaperTemplatesAsync();
        templates.Should().BeEmpty();

        var viewerWrite = async () => await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest("Test", null, 300, null, null));
        await viewerWrite.Should().ThrowAsync<TenantIsolationException>();

        // ItSupport cannot read or write
        ctx.SetUser(Guid.NewGuid(), "support@acme.test", false, TenantRole.ItSupport);
        var supportRead = async () => await svc.GetWallpaperTemplatesAsync();
        await supportRead.Should().ThrowAsync<TenantIsolationException>();
    }

    [Fact]
    public async Task UploadSecurity_RejectsSpoofedExecutableSvgAndOversizedFiles()
    {
        var storage = CreateStorage(maxBytes: 1024);
        var tenantId = Guid.NewGuid();
        var tplId = Guid.NewGuid();

        // 1. Spoofed EXE renamed to .png
        await using var exeStream = new MemoryStream(Encoding.ASCII.GetBytes("MZ\x90\x00fake-pe-executable"));
        var exeAct = async () => await storage.SaveValidatedImageAsync(tenantId, tplId, "desktop", "evil.png", "image/png", exeStream);
        await exeAct.Should().ThrowAsync<ValidationException>();

        // 2. SVG rejected
        await using var svgStream = new MemoryStream(Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'></svg>"));
        var svgAct = async () => await storage.SaveValidatedImageAsync(tenantId, tplId, "desktop", "vector.svg", "image/svg+xml", svgStream);
        await svgAct.Should().ThrowAsync<ValidationException>();

        // 3. Oversized rejected
        var bigBytes = new byte[2048];
        await using var bigStream = new MemoryStream(bigBytes);
        var bigAct = async () => await storage.SaveValidatedImageAsync(tenantId, tplId, "desktop", "big.png", "image/png", bigStream);
        await bigAct.Should().ThrowAsync<ValidationException>();

        // 4. Valid PNG succeeds with SHA-256 and dimensions
        await using var validStream = new MemoryStream(CreateValidPngBytes(1920, 1080));
        var stored = await storage.SaveValidatedImageAsync(tenantId, tplId, "desktop", "../../traversal.png", "image/png", validStream);
        stored.Width.Should().Be(1920);
        stored.Height.Should().Be(1080);
        stored.Sha256Hash.Should().HaveLength(64);
        stored.StoragePath.Should().NotContain("..");
    }

    [Fact]
    public async Task ScreenLockBounds_AndDeleteGuard_Enforced()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(ScreenLockBounds_AndDeleteGuard_Enforced));
        var storage = CreateStorage();
        ctx.SetTenant(Guid.NewGuid(), "acme");
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);
        var svc = CreateService(db, ctx, storage);

        // Reject 1..59s and > 599940s
        var invalidLow = async () => await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest("Bad", null, 30, null, null));
        await invalidLow.Should().ThrowAsync<ValidationException>();

        var invalidHigh = async () => await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest("BadHigh", null, 600000, null, null));
        await invalidHigh.Should().ThrowAsync<ValidationException>();

        // Reject negative AC/DC
        var invalidNeg = async () => await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest("Bad2", null, 60, -1, null));
        await invalidNeg.Should().ThrowAsync<ValidationException>();

        // Accept 0 and >= 60, block delete when referenced by active rule
        var created = await svc.CreateScreenLockTemplateAsync(new CreateScreenLockTemplateRequest("Valid", null, 120, 5, 3, ApplyToAllDevices: true));
        var delAct = async () => await svc.DeleteScreenLockTemplateAsync(created.Id);
        await delAct.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task PartialSuccessStatus_PersistsIndependentStatuses()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(PartialSuccessStatus_PersistsIndependentStatuses));
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        ctx.SetTenant(tenantId, "acme");
        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "HOME-PC", OperatingSystem = "Windows 11 Home" };
        db.Devices.Add(device);
        await db.SaveChangesAsync();

        var svc = CreateService(db, ctx, storage);
        var broadcast = await svc.ReportDeviceStatusAsync(device, new AgentWallpaperStatusReportRequest(
            EffectiveWallpaperRuleId: null,
            EffectiveWallpaperTemplateId: null,
            WallpaperVersionHash: "abc",
            EffectiveScreenLockRuleId: null,
            EffectiveScreenLockTemplateId: null,
            ScreenLockVersionHash: "def",
            DesktopStatus: WallpaperApplyStatus.Applied,
            LockScreenStatus: WallpaperApplyStatus.Unsupported,
            ScreenLockStatus: ScreenLockApplyStatus.Applied,
            DetectedOsEdition: "Windows 11 Home (Core)",
            AppliedInactivityTimeoutSecs: 300,
            AppliedMonitorTimeoutAcMinutes: 10,
            AppliedMonitorTimeoutDcMinutes: 5,
            DesktopErrorMessage: null,
            LockScreenErrorMessage: "PersonalizationCSP unsupported on Home",
            ScreenLockErrorMessage: null,
            PolicyConflictDetected: false,
            ConflictDetails: null
        ));

        broadcast.DesktopStatus.Should().Be(WallpaperApplyStatus.Applied);
        broadcast.LockScreenStatus.Should().Be(WallpaperApplyStatus.Unsupported);
        broadcast.ScreenLockStatus.Should().Be(ScreenLockApplyStatus.Applied);

        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);
        var filtered = await svc.GetDeviceStatusesAsync(null, null, device.Id, 1, 10);
        filtered.Total.Should().Be(1);
        filtered.Data[0].AppliedInactivityTimeoutSecs.Should().Be(300);
    }

    [Fact]
    public async Task AgentDownloadEndpoints_ReturnNotFoundJson_WhenArtifactsMissing()
    {
        var emptyDir = Path.Combine(_tempRoot, "missing-agent");
        Directory.CreateDirectory(emptyDir);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AgentArtifacts:Directory"] = emptyDir })
            .Build();

        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(AgentDownloadEndpoints_ReturnNotFoundJson_WhenArtifactsMissing));
        var enrollmentSvc = new DeviceAndMonitoringServices(db, ctx, new FakeAuditService());
        var orgSvc = new OrgEnrollmentService(db, ctx, new FakeAuditService(), new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider()));
        var controller = new DeviceEnrollmentController(
            enrollmentSvc,
            orgSvc,
            new FakeHostEnvironment { ContentRootPath = _tempRoot },
            config,
            NullLogger<DeviceEnrollmentController>.Instance);

        var exeRes = controller.DownloadAgentExe() as NotFoundObjectResult;
        exeRes.Should().NotBeNull();
        exeRes!.StatusCode.Should().Be(404);

        var zipRes = await controller.DownloadAgentZip(CancellationToken.None) as NotFoundObjectResult;
        zipRes.Should().NotBeNull();
        zipRes!.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task CreateInvitation_MasksPlaintextTokenInAuditLog()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(CreateInvitation_MasksPlaintextTokenInAuditLog));
        var tenantId = Guid.NewGuid();
        ctx.SetTenant(tenantId, "acme");
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        string? capturedNewValues = null;
        var capturingAudit = new CapturingAuditService(json => capturedNewValues = json);
        var svc = new DeviceAndMonitoringServices(db, ctx, capturingAudit);

        var inv = await svc.CreateInvitationAsync(new CreateEnrollmentInvitationRequest(null, 24));
        inv.EnrollmentToken.Should().NotBeNullOrWhiteSpace();
        capturedNewValues.Should().NotBeNull();
        capturedNewValues!.Should().NotContain(inv.EnrollmentToken);
        capturedNewValues.Should().Contain("***");
    }

    [Fact]
    public async Task UpdatingExistingTemplate_ChangesVersionHash_AndReturnsUpdatedMetadataFromEffective()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(UpdatingExistingTemplate_ChangesVersionHash_AndReturnsUpdatedMetadataFromEffective));
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        ctx.SetTenant(tenantId, "acme");
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-UPD", OperatingSystem = "Windows 11 Pro" };
        db.Devices.Add(device);
        await db.SaveChangesAsync();

        var svc = CreateService(db, ctx, storage);
        await using var png1 = new MemoryStream(CreateValidPngBytes(1920, 1080));
        var created = await svc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "V1", null, WallpaperStyle.Fill, false, true, null, "v1.png", "image/png", png1));

        var eff1 = await svc.GetEffectivePolicyForDeviceAsync(device);
        eff1.Should().NotBeNull();
        var hash1 = eff1!.Wallpaper!.VersionHash;

        // Update template with new image & new style
        await using var png2 = new MemoryStream(CreateValidPngBytes(2560, 1440));
        var updated = await svc.UpdateWallpaperTemplateAsync(created.Id, new UpdateWallpaperTemplateInput(
            "V2", "Updated", WallpaperStyle.Fit, false, true, "v2.png", "image/png", png2));

        updated.DesktopSha256Hash.Should().NotBe(created.DesktopSha256Hash);
        var eff2 = await svc.GetEffectivePolicyForDeviceAsync(device);
        eff2!.Wallpaper!.VersionHash.Should().NotBe(hash1);
        eff2.Wallpaper.WallpaperStyle.Should().Be(WallpaperStyle.Fit);
    }

    [Fact]
    public void ActiveWallpaperJson_CamelCaseSchema_RoundTripsCleanly()
    {
        var opts = new System.Text.Json.JsonSerializerOptions
        {
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };
        var payload = new
        {
            versionHash = "abc12345",
            templateId = Guid.NewGuid(),
            desktopImagePath = @"C:\ProgramData\OmniAsset\Wallpapers\test-abc12345.png",
            desktopSha256 = "deadbeef",
            wallpaperStyle = 1,
            resetDesktop = false,
            updatedAtUtc = DateTime.UtcNow
        };

        var json = System.Text.Json.JsonSerializer.Serialize(payload, opts);
        json.Should().Contain("\"versionHash\":");
        json.Should().Contain("\"desktopImagePath\":");
        json.Should().Contain("\"desktopSha256\":");
        json.Should().Contain("\"wallpaperStyle\":");
        json.Should().Contain("\"resetDesktop\":");

        using var doc = System.Text.Json.JsonDocument.Parse(json);
        doc.RootElement.GetProperty("versionHash").GetString().Should().Be("abc12345");
        doc.RootElement.GetProperty("wallpaperStyle").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task AgentContext_NullTenantId_ReturnsEffectiveRules_DownloadStream_AndUpsertsStatus()
    {
        var dbName = nameof(AgentContext_NullTenantId_ReturnsEffectiveRules_DownloadStream_AndUpsertsStatus);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        adminCtx.SetTenant(tenantId, "acme");
        adminCtx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var dept = new Department { Id = Guid.NewGuid(), TenantId = tenantId, Name = "IT", Code = "IT" };
        var emp = new Employee { Id = Guid.NewGuid(), TenantId = tenantId, EmployeeCode = "E9", FullName = "Bob", OfficialEmail = "bob@acme.test", DepartmentId = dept.Id };
        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-AGENT", OperatingSystem = "Windows 11 Pro" };
        var asset = new Asset { Id = Guid.NewGuid(), TenantId = tenantId, AssetId = "A-9", NormalizedHostname = "pc-agent", AssetType = "Laptop", EmployeeId = emp.Id, DeviceId = device.Id };
        device.AssetId = asset.Id;
        var otherDevice = new Device { Id = Guid.NewGuid(), TenantId = otherTenantId, Hostname = "PC-OTHER", OperatingSystem = "Windows 11 Pro" };

        adminDb.Departments.Add(dept);
        adminDb.Employees.Add(emp);
        adminDb.Devices.AddRange(device, otherDevice);
        adminDb.Assets.Add(asset);
        await adminDb.SaveChangesAsync();

        var adminSvc = CreateService(adminDb, adminCtx, storage);
        await using var png = new MemoryStream(CreateValidPngBytes());
        var tpl = await adminSvc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "AgentTest", null, WallpaperStyle.Fill, false, true, null, "agent.png", "image/png", png));

        // Simulate real AgentTelemetryController request: CurrentTenantId == null, IsPlatformAdmin == false
        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        agentCtx.CurrentTenantId.Should().BeNull();
        agentCtx.IsPlatformAdmin.Should().BeFalse();
        var agentSvc = CreateService(agentDb, agentCtx, storage);

        var eff = await agentSvc.GetEffectivePolicyForDeviceAsync(device);
        eff.Should().NotBeNull();
        eff!.Wallpaper!.TemplateId.Should().Be(tpl.Id);

        var (stream, contentType, _) = await agentSvc.OpenTemplateDownloadForDeviceAsync(device, tpl.Id, "desktop");
        contentType.Should().Be("image/png");
        stream.Dispose();

        // Cross-tenant device denied
        var crossAct = async () => await agentSvc.OpenTemplateDownloadForDeviceAsync(otherDevice, tpl.Id, "desktop");
        await crossAct.Should().ThrowAsync<TenantIsolationException>();

        // Status insert + update under null tenant context
        await agentSvc.ReportDeviceStatusAsync(device, new AgentWallpaperStatusReportRequest(
            eff.Wallpaper.RuleId, tpl.Id, eff.Wallpaper.VersionHash, null, null, null,
            WallpaperApplyStatus.Applied, WallpaperApplyStatus.NotConfigured, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Pro", null, null, null, null, null, null, false, null));

        await agentSvc.ReportDeviceStatusAsync(device, new AgentWallpaperStatusReportRequest(
            eff.Wallpaper.RuleId, tpl.Id, eff.Wallpaper.VersionHash, null, null, null,
            WallpaperApplyStatus.Applied, WallpaperApplyStatus.NotConfigured, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Pro", null, null, null, null, null, null, false, null));

        adminDb.DevicePolicyStatuses.Count(s => s.DeviceId == device.Id).Should().Be(1);
    }

    [Fact]
    public async Task AgentContext_NullTenantId_ExcludesSoftDeletedTemplates()
    {
        var dbName = nameof(AgentContext_NullTenantId_ExcludesSoftDeletedTemplates);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        adminCtx.SetTenant(tenantId, "acme");
        adminCtx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-DEL", OperatingSystem = "Windows 11 Pro" };
        adminDb.Devices.Add(device);
        await adminDb.SaveChangesAsync();

        var adminSvc = CreateService(adminDb, adminCtx, storage);
        await using var png = new MemoryStream(CreateValidPngBytes());
        var tpl = await adminSvc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "SoftDel", null, WallpaperStyle.Fill, false, true, null, "sd.png", "image/png", png));

        // Soft-delete directly to test IgnoreQueryFilters guard
        var entity = await adminDb.WallpaperTemplates.FindAsync(tpl.Id);
        entity!.IsDeleted = true;
        await adminDb.SaveChangesAsync();

        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var agentSvc = CreateService(agentDb, agentCtx, storage);
        var eff = await agentSvc.GetEffectivePolicyForDeviceAsync(device);
        eff.Should().BeNull();
    }

    [Fact]
    public async Task RepeatUpdates_SwitchTemplateAToBToA_GeneratesDistinctVersionHashes()
    {
        var dbName = nameof(RepeatUpdates_SwitchTemplateAToBToA_GeneratesDistinctVersionHashes);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        adminCtx.SetTenant(tenantId, "acme");
        adminCtx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-REPEAT", OperatingSystem = "Windows 11 Pro" };
        adminDb.Devices.Add(device);
        await adminDb.SaveChangesAsync();

        var adminSvc = CreateService(adminDb, adminCtx, storage);
        await using var pngA = new MemoryStream(CreateValidPngBytes(1920, 1080));
        var tplA = await adminSvc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "Template A", null, WallpaperStyle.Fill, false, false, null, "a.png", "image/png", pngA));

        await using var pngB = new MemoryStream(CreateValidPngBytes(2560, 1440));
        var tplB = await adminSvc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "Template B", null, WallpaperStyle.Fit, false, false, null, "b.png", "image/png", pngB));

        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var agentSvc = CreateService(agentDb, agentCtx, storage);

        // Apply A -> B -> A
        await adminSvc.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.AllTenantDevices, null, null, tplA.Id, null, null));
        var eff1 = await agentSvc.GetEffectivePolicyForDeviceAsync(device);

        await Task.Delay(15);
        await adminSvc.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.AllTenantDevices, null, null, tplB.Id, null, null));
        var eff2 = await agentSvc.GetEffectivePolicyForDeviceAsync(device);

        await Task.Delay(15);
        await adminSvc.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.AllTenantDevices, null, null, tplA.Id, null, null));
        var eff3 = await agentSvc.GetEffectivePolicyForDeviceAsync(device);

        eff1!.Wallpaper!.TemplateId.Should().Be(tplA.Id);
        eff2!.Wallpaper!.TemplateId.Should().Be(tplB.Id);
        eff3!.Wallpaper!.TemplateId.Should().Be(tplA.Id);

        eff2.Wallpaper.VersionHash.Should().NotBe(eff1.Wallpaper.VersionHash);
        eff3.Wallpaper.VersionHash.Should().NotBe(eff2.Wallpaper.VersionHash);
        eff3.Wallpaper.VersionHash.Should().NotBe(eff1.Wallpaper.VersionHash);
    }

    [Fact]
    public async Task RepeatUpdates_ApplyAfterReset_SupersedesResetRule()
    {
        var dbName = nameof(RepeatUpdates_ApplyAfterReset_SupersedesResetRule);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        adminCtx.SetTenant(tenantId, "acme");
        adminCtx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var dept = new Department { Id = Guid.NewGuid(), TenantId = tenantId, Name = "Engineering", Code = "ENG" };
        var emp = new Employee { Id = Guid.NewGuid(), TenantId = tenantId, EmployeeCode = "E01", FullName = "Test", OfficialEmail = "t@acme.test", DepartmentId = dept.Id };
        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-RST", OperatingSystem = "Windows 11 Pro" };
        var asset = new Asset { Id = Guid.NewGuid(), TenantId = tenantId, AssetId = "AST-01", NormalizedHostname = "pc-rst", AssetType = "Laptop", EmployeeId = emp.Id, DeviceId = device.Id };
        device.AssetId = asset.Id;
        adminDb.Departments.Add(dept);
        adminDb.Employees.Add(emp);
        adminDb.Assets.Add(asset);
        adminDb.Devices.Add(device);
        await adminDb.SaveChangesAsync();

        var adminSvc = CreateService(adminDb, adminCtx, storage);
        await using var png = new MemoryStream(CreateValidPngBytes());
        var tpl = await adminSvc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "Corp WP", null, WallpaperStyle.Fill, false, true, null, "corp.png", "image/png", png));

        await adminSvc.ResetDeviceAsync(device.Id, new ResetDevicePolicyRequest(ResetDesktop: true, ResetLockScreen: false, ResetScreenLockTimeout: false));

        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var agentSvc = CreateService(agentDb, agentCtx, storage);
        var effReset = await agentSvc.GetEffectivePolicyForDeviceAsync(device);
        effReset!.Wallpaper!.ResetDesktop.Should().BeTrue();

        // Department-level apply should deactivate the device's stale reset rule
        await adminSvc.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.Department, null, dept.Id, tpl.Id, null, null));

        var effAfter = await agentSvc.GetEffectivePolicyForDeviceAsync(device);
        effAfter!.Wallpaper!.ResetDesktop.Should().BeFalse();
        effAfter.Wallpaper.TemplateId.Should().Be(tpl.Id);
    }

    [Fact]
    public async Task ReportDeviceStatusAsync_MultipleSequentialUpdates_IncrementsAttemptCount()
    {
        var dbName = nameof(ReportDeviceStatusAsync_MultipleSequentialUpdates_IncrementsAttemptCount);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        adminCtx.SetTenant(tenantId, "acme");
        adminCtx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-SEQ", OperatingSystem = "Windows 11 Pro" };
        adminDb.Devices.Add(device);
        await adminDb.SaveChangesAsync();

        var adminSvc = CreateService(adminDb, adminCtx, storage);
        await using var png = new MemoryStream(CreateValidPngBytes());
        var tpl = await adminSvc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "Seq WP", null, WallpaperStyle.Fill, false, true, null, "seq.png", "image/png", png));

        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        agentCtx.CurrentTenantId.Should().BeNull();
        agentCtx.IsPlatformAdmin.Should().BeFalse();
        var agentSvc = CreateService(agentDb, agentCtx, storage);

        await agentSvc.ReportDeviceStatusAsync(device, new AgentWallpaperStatusReportRequest(
            null, tpl.Id, "hash-v1", null, null, null,
            WallpaperApplyStatus.Applied, WallpaperApplyStatus.NotConfigured, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Pro", null, null, null, null, null, null, false, null));

        await agentSvc.ReportDeviceStatusAsync(device, new AgentWallpaperStatusReportRequest(
            null, tpl.Id, "hash-v2", null, null, null,
            WallpaperApplyStatus.Applied, WallpaperApplyStatus.NotConfigured, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Pro", null, null, null, null, null, null, false, null));

        var status = adminDb.DevicePolicyStatuses.Single(s => s.DeviceId == device.Id);
        status.WallpaperVersionHash.Should().Be("hash-v2");
        status.DesktopStatus.Should().Be(WallpaperApplyStatus.Applied);
        status.AttemptCount.Should().Be(2);
    }

    [Fact]
    public async Task EditTemplateStyleAndUseDesktopForLockScreen_UpdatesHashAndResolvesLockUrl()
    {
        var dbName = nameof(EditTemplateStyleAndUseDesktopForLockScreen_UpdatesHashAndResolvesLockUrl);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        adminCtx.SetTenant(tenantId, "acme");
        adminCtx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-LOCK", OperatingSystem = "Windows 11 Home Single Language" };
        adminDb.Devices.Add(device);
        await adminDb.SaveChangesAsync();

        var adminSvc = CreateService(adminDb, adminCtx, storage);
        await using var png = new MemoryStream(CreateValidPngBytes());
        var tpl = await adminSvc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "Corp Lock", null, WallpaperStyle.Fill, true, true, null, "lock.png", "image/png", png));

        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        agentCtx.CurrentTenantId.Should().BeNull();
        agentCtx.IsPlatformAdmin.Should().BeFalse();
        var agentSvc = CreateService(agentDb, agentCtx, storage);

        var effBefore = await agentSvc.GetEffectivePolicyForDeviceAsync(device);
        effBefore!.Wallpaper!.ApplyLockScreen.Should().BeTrue();
        effBefore.Wallpaper.LockScreenDownloadPath.Should().Be($"/api/v1/agent/wallpapers/templates/{tpl.Id}/download/desktop");
        effBefore.Wallpaper.LockScreenSha256Hash.Should().Be(effBefore.Wallpaper.DesktopSha256Hash);

        await Task.Delay(15);
        await adminSvc.UpdateWallpaperTemplateAsync(tpl.Id, new UpdateWallpaperTemplateInput(
            "Corp Lock", null, WallpaperStyle.Fit, true, true));

        var effAfter = await agentSvc.GetEffectivePolicyForDeviceAsync(device);
        effAfter!.Wallpaper!.WallpaperStyle.Should().Be(WallpaperStyle.Fit);
        effAfter.Wallpaper.VersionHash.Should().NotBe(effBefore.Wallpaper.VersionHash);

        await agentSvc.ReportDeviceStatusAsync(device, new AgentWallpaperStatusReportRequest(
            effAfter.Wallpaper.RuleId, tpl.Id, effAfter.Wallpaper.VersionHash, null, null, null,
            WallpaperApplyStatus.Applied, WallpaperApplyStatus.Unsupported, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Home Single Language (CoreSingleLanguage)", null, null, null, null, "0x80070005: Access denied", null, false, null));

        var status = adminDb.DevicePolicyStatuses.Single(s => s.DeviceId == device.Id);
        status.DesktopStatus.Should().Be(WallpaperApplyStatus.Applied);
        status.LockScreenStatus.Should().Be(WallpaperApplyStatus.Unsupported);
    }

    [Fact]
    public async Task Diagnostics_ReportsReasonsForPendingResetFailedUnsupportedAndOutOfSync()
    {
        var dbName = nameof(Diagnostics_ReportsReasonsForPendingResetFailedUnsupportedAndOutOfSync);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantId = Guid.NewGuid();
        adminCtx.SetTenant(tenantId, "acme");
        adminCtx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var dPending = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-01-PEND", OperatingSystem = "Windows 11 Pro", LastHeartbeatUtc = DateTime.UtcNow };
        var dReset = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-02-RST", OperatingSystem = "Windows 11 Pro", LastHeartbeatUtc = DateTime.UtcNow };
        var dFailed = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-03-FAIL", OperatingSystem = "Windows 11 Home", LastHeartbeatUtc = DateTime.UtcNow };
        var dOutOfSync = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-04-SYNC", OperatingSystem = "Windows 11 Pro", LastHeartbeatUtc = DateTime.UtcNow };
        adminDb.Devices.AddRange(dPending, dReset, dFailed, dOutOfSync);
        await adminDb.SaveChangesAsync();

        var adminSvc = CreateService(adminDb, adminCtx, storage);
        await using var png = new MemoryStream(CreateValidPngBytes());
        var tpl = await adminSvc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "Diag WP", null, WallpaperStyle.Fill, true, true, null, "diag.png", "image/png", png));

        await adminSvc.ResetDeviceAsync(dReset.Id, new ResetDevicePolicyRequest(ResetDesktop: true, ResetLockScreen: true, ResetScreenLockTimeout: false));

        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var agentSvc = CreateService(agentDb, agentCtx, storage);
        await agentSvc.ReportDeviceStatusAsync(dFailed, new AgentWallpaperStatusReportRequest(
            null, tpl.Id, "stale-hash", null, null, null,
            WallpaperApplyStatus.Failed, WallpaperApplyStatus.Unsupported, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Home", null, null, null, "Helper missing", "0x80070005: Denied", null, false, null));

        await agentSvc.ReportDeviceStatusAsync(dOutOfSync, new AgentWallpaperStatusReportRequest(
            null, tpl.Id, "old-hash-123", null, null, null,
            WallpaperApplyStatus.Applied, WallpaperApplyStatus.Applied, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Pro", null, null, null, null, null, null, false, null));

        var result = await adminSvc.GetDeviceStatusesAsync(null, null, null, 1, 50);
        var pendingRow = result.Data.Single(x => x.DeviceId == dPending.Id);
        pendingRow.IsOutOfSync.Should().BeTrue();
        pendingRow.DesktopReason.Should().Contain("Pending");

        var resetRow = result.Data.Single(x => x.DeviceId == dReset.Id);
        resetRow.IsOverriddenByResetRule.Should().BeTrue();
        resetRow.DesktopReason.Should().Contain("Overridden");

        var failedRow = result.Data.Single(x => x.DeviceId == dFailed.Id);
        failedRow.DesktopReason.Should().Be("Helper missing");
        failedRow.LockScreenReason.Should().Be("0x80070005: Denied");

        var oosRow = result.Data.Single(x => x.DeviceId == dOutOfSync.Id);
        oosRow.IsOutOfSync.Should().BeTrue();
        oosRow.AppliedVersionHash.Should().Be("old-hash-123");
        oosRow.ExpectedVersionHash.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task RepushDeviceAsync_EnforcesTenantIsolationAndMarksPending()
    {
        var dbName = nameof(RepushDeviceAsync_EnforcesTenantIsolationAndMarksPending);
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        ctx.SetTenant(tenantA, "tenant-a");
        ctx.SetUser(Guid.NewGuid(), "admin@a.test", false, TenantRole.TenantAdmin);
        var devA = new Device { Id = Guid.NewGuid(), TenantId = tenantA, Hostname = "PC-A", OperatingSystem = "Windows 11 Pro" };
        var devB = new Device { Id = Guid.NewGuid(), TenantId = tenantB, Hostname = "PC-B", OperatingSystem = "Windows 11 Pro" };
        db.Devices.AddRange(devA, devB);
        await db.SaveChangesAsync();

        var svc = CreateService(db, ctx, storage);
        await using var png = new MemoryStream(CreateValidPngBytes());
        var tpl = await svc.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "A WP", null, WallpaperStyle.Fill, false, true, null, "a.png", "image/png", png));

        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var agentSvc = CreateService(agentDb, agentCtx, storage);
        await agentSvc.ReportDeviceStatusAsync(devA, new AgentWallpaperStatusReportRequest(
            null, tpl.Id, "hash-a", null, null, null,
            WallpaperApplyStatus.Applied, WallpaperApplyStatus.NotConfigured, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Pro", null, null, null, null, null, null, false, null));

        // Tenant A cannot re-push Tenant B's device
        var crossTenant = async () => await svc.RepushDeviceAsync(devB.Id);
        await crossTenant.Should().ThrowAsync<NotFoundException>();

        await svc.RepushDeviceAsync(devA.Id);
        var statusA = db.DevicePolicyStatuses.Single(s => s.DeviceId == devA.Id);
        statusA.DesktopStatus.Should().Be(WallpaperApplyStatus.Pending);
        statusA.WallpaperVersionHash.Should().BeNull();
    }

    [Fact]
    public async Task AutoReplace_IndividualDeviceAndGlobalRules_DeactivatesOldAndMarksPendingWithoutManualRemoval()
    {
        var dbName = nameof(AutoReplace_IndividualDeviceAndGlobalRules_DeactivatesOldAndMarksPendingWithoutManualRemoval);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var storage = CreateStorage();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        adminCtx.SetTenant(tenantA, "tenant-a");
        adminCtx.SetUser(Guid.NewGuid(), "admin@a.test", false, TenantRole.TenantAdmin);
        var devA = new Device { Id = Guid.NewGuid(), TenantId = tenantA, Hostname = "PC-A", OperatingSystem = "Windows 11 Pro" };
        adminDb.Devices.Add(devA);

        var (dbB, ctxB, _) = TestDbContextFactory.CreateInMemory(dbName);
        ctxB.SetTenant(tenantB, "tenant-b");
        ctxB.SetUser(Guid.NewGuid(), "admin@b.test", false, TenantRole.TenantAdmin);
        var devB = new Device { Id = Guid.NewGuid(), TenantId = tenantB, Hostname = "PC-B", OperatingSystem = "Windows 11 Pro" };
        dbB.Devices.Add(devB);
        await adminDb.SaveChangesAsync();
        await dbB.SaveChangesAsync();

        var svcA = CreateService(adminDb, adminCtx, storage);
        var svcB = CreateService(dbB, ctxB, storage);

        await using var png1 = new MemoryStream(CreateValidPngBytes(1920, 1080));
        var tpl1 = await svcA.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "WP 1", null, WallpaperStyle.Fill, false, false, null, "1.png", "image/png", png1));
        await using var png2 = new MemoryStream(CreateValidPngBytes(2560, 1440));
        var tpl2 = await svcA.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "WP 2", null, WallpaperStyle.Fit, false, false, null, "2.png", "image/png", png2));

        await using var pngB = new MemoryStream(CreateValidPngBytes(1920, 1080));
        var tplB = await svcB.CreateWallpaperTemplateAsync(new CreateWallpaperTemplateInput(
            "WP B", null, WallpaperStyle.Fill, false, true, null, "b.png", "image/png", pngB));

        // 1. Assign Rule A to devA, simulate Applied, then assign Rule B without removing Rule A
        var ruleA = await svcA.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.IndividualDevice, devA.Id, null, tpl1.Id, null));

        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var agentSvc = CreateService(agentDb, agentCtx, storage);
        var eff1 = await agentSvc.GetEffectivePolicyForDeviceAsync(devA);
        await agentSvc.ReportDeviceStatusAsync(devA, new AgentWallpaperStatusReportRequest(
            eff1!.Wallpaper!.RuleId, tpl1.Id, eff1.Wallpaper.VersionHash, null, null, null,
            WallpaperApplyStatus.Applied, WallpaperApplyStatus.NotConfigured, ScreenLockApplyStatus.NotConfigured,
            "Windows 11 Pro", null, null, null, null, null, null, false, null));

        var ruleB = await svcA.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.IndividualDevice, devA.Id, null, tpl2.Id, null));

        (await adminDb.DeviceConfigurationRules.FindAsync(ruleA.Id))!.IsActive.Should().BeFalse();
        (await adminDb.DeviceConfigurationRules.FindAsync(ruleB.Id))!.IsActive.Should().BeTrue();

        var eff2 = await agentSvc.GetEffectivePolicyForDeviceAsync(devA);
        eff2!.Wallpaper!.TemplateId.Should().Be(tpl2.Id);

        var stAfterDeviceReplace = adminDb.DevicePolicyStatuses.Single(s => s.DeviceId == devA.Id);
        stAfterDeviceReplace.DesktopStatus.Should().Be(WallpaperApplyStatus.Pending);

        // 2. Active IsResetRule on devA is automatically deactivated when assigning new wallpaper
        await svcA.ResetDeviceAsync(devA.Id, new ResetDevicePolicyRequest(true, true, false));
        await svcA.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.IndividualDevice, devA.Id, null, tpl1.Id, null));
        var effAfterReset = await agentSvc.GetEffectivePolicyForDeviceAsync(devA);
        effAfterReset!.Wallpaper!.ResetDesktop.Should().BeFalse();
        effAfterReset.Wallpaper.TemplateId.Should().Be(tpl1.Id);

        // 3. Global AllTenantDevices with ReplaceOverrides=true deactivates prior device overrides & previous global rules
        var global1 = await svcA.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.AllTenantDevices, null, null, tpl1.Id, null));
        var global2 = await svcA.ApplyRuleAsync(new ApplyConfigurationRuleRequest(
            ConfigurationRuleType.Wallpaper, ConfigurationTargetType.AllTenantDevices, null, null, tpl2.Id, null, null, ReplaceOverrides: true));

        (await adminDb.DeviceConfigurationRules.FindAsync(global1.Id))!.IsActive.Should().BeFalse();
        (await adminDb.DeviceConfigurationRules.FindAsync(global2.Id))!.IsActive.Should().BeTrue();
        (await agentSvc.GetEffectivePolicyForDeviceAsync(devA))!.Wallpaper!.TemplateId.Should().Be(tpl2.Id);

        // 4. Tenant B's active global rule was never deactivated by Tenant A
        (await agentSvc.GetEffectivePolicyForDeviceAsync(devB))!.Wallpaper!.TemplateId.Should().Be(tplB.Id);
    }

    private sealed class CapturingAuditService(Action<string> onLog) : IAuditService
    {
        public Task LogTenantActivityAsync(string action, string entityName, string? entityId, object? oldValues = null, object? newValues = null)
        {
            onLog(System.Text.Json.JsonSerializer.Serialize(newValues));
            return Task.CompletedTask;
        }

        public Task LogPlatformActivityAsync(string action, Guid? targetTenantId, string details) => Task.CompletedTask;
    }
}
