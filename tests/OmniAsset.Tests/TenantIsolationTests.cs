using FluentAssertions;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Services;
using OmniAsset.Tests.TestHelpers;
using Xunit;

namespace OmniAsset.Tests;

public class TenantIsolationTests
{
    [Fact]
    public async Task TenantA_Cannot_Read_TenantB_Assets()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(TenantA_Cannot_Read_TenantB_Assets));
        var audit = new AuditService(db, context);
        var assetService = new AssetService(db, context, audit, new FakeAssetWorkflowNotifier());

        var tenantAId = Guid.NewGuid();
        var tenantBId = Guid.NewGuid();

        // Seed an asset in Tenant B
        var assetB = new Asset
        {
            Id = Guid.NewGuid(),
            TenantId = tenantBId,
            AssetId = "CORP/B/001",
            NormalizedHostname = "CORP-B-001",
            Manufacturer = "Dell",
            Model = "Latitude 7420",
            SerialNumber = "SN-B-123",
            Status = AssetStatus.InStock
        };
        db.Assets.Add(assetB);
        await db.SaveChangesAsync();

        // Set context to Tenant A
        context.SetTenant(tenantAId);
        context.SetUser(Guid.NewGuid(), "admin@tenantA.com", false, TenantRole.TenantAdmin);

        // Attempt to read assets from Tenant A
        var assetsForTenantA = await assetService.GetAssetsAsync(null, null, null, null, 1, 10);
        assetsForTenantA.Should().BeEmpty();

        // Attempt direct access by Tenant B's Asset ID
        var act = async () => await assetService.GetAssetByIdAsync(assetB.Id);
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CrossTenant_EmployeeAssignment_IsStrictlyPrevented()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(CrossTenant_EmployeeAssignment_IsStrictlyPrevented));
        var audit = new AuditService(db, context);
        var assetService = new AssetService(db, context, audit, new FakeAssetWorkflowNotifier());

        var tenantAId = Guid.NewGuid();
        var tenantBId = Guid.NewGuid();

        // Tenant A asset
        var assetA = new Asset
        {
            Id = Guid.NewGuid(),
            TenantId = tenantAId,
            AssetId = "CORP/A/001",
            NormalizedHostname = "CORP-A-001",
            Manufacturer = "Lenovo",
            Model = "ThinkPad X1",
            SerialNumber = "SN-A-999",
            Status = AssetStatus.InStock
        };

        // Tenant B employee
        var employeeB = new Employee
        {
            Id = Guid.NewGuid(),
            TenantId = tenantBId,
            EmployeeCode = "EMP-B-001",
            FullName = "Tenant B User",
            OfficialEmail = "user@tenantb.com",
            Designation = "Engineer",
            OfficeLocation = "Remote",
            Status = EmploymentStatus.Active
        };

        db.Assets.Add(assetA);
        db.Employees.Add(employeeB);
        await db.SaveChangesAsync();

        // Context is Tenant A
        context.SetTenant(tenantAId);
        context.SetUser(Guid.NewGuid(), "admin@tenanta.com", false, TenantRole.TenantAdmin);

        // Malicious or accidental attempt: Assign Tenant B employee to Tenant A asset
        var assignDto = new AssignAssetDto(employeeB.Id, "Cross-tenant attack test");
        var act = async () => await assetService.AssignAssetAsync(assetA.Id, assignDto);

        await act.Should().ThrowAsync<TenantIsolationException>()
            .WithMessage("*Employee does not exist in the current tenant*");
    }

    [Fact]
    public async Task TenantA_Cannot_Access_Or_Revoke_TenantB_Devices()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(TenantA_Cannot_Access_Or_Revoke_TenantB_Devices));
        var audit = new AuditService(db, context);
        var deviceService = new DeviceAndMonitoringServices(db, context, audit);

        var tenantAId = Guid.NewGuid();
        var tenantBId = Guid.NewGuid();

        var deviceB = new Device
        {
            Id = Guid.NewGuid(),
            TenantId = tenantBId,
            Hostname = "NODE-TENANT-B",
            OperatingSystem = "Windows 11 Enterprise",
            PrimaryIpAddress = "10.0.0.55",
            SystemSerialNumber = "SN-DEV-B",
            Status = DeviceStatus.Online
        };
        db.Devices.Add(deviceB);
        await db.SaveChangesAsync();

        // Context: Tenant A
        context.SetTenant(tenantAId);
        context.SetUser(Guid.NewGuid(), "admin@tenanta.com", false, TenantRole.TenantAdmin);

        // Attempt reading Tenant B device
        var actGet = async () => await deviceService.GetDeviceByIdAsync(deviceB.Id);
        await actGet.Should().ThrowAsync<NotFoundException>();

        // Attempt revoking Tenant B device
        var actRevoke = async () => await deviceService.RevokeDeviceAsync(deviceB.Id, "Unauthorized revoke attempt");
        await actRevoke.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task TenantA_Cannot_Access_TenantB_Locations_Or_AuditLogs()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(TenantA_Cannot_Access_TenantB_Locations_Or_AuditLogs));
        var audit = new AuditService(db, context);
        var dashAndLoc = new DashboardAndLocationServices(db, context, audit);

        var tenantAId = Guid.NewGuid();
        var tenantBId = Guid.NewGuid();

        var deviceB = new Device
        {
            Id = Guid.NewGuid(),
            TenantId = tenantBId,
            Hostname = "LAPTOP-TENANT-B",
            Status = DeviceStatus.Online
        };
        var locationB = new DeviceLocation
        {
            Id = Guid.NewGuid(),
            TenantId = tenantBId,
            DeviceId = deviceB.Id,
            Latitude = 37.7749,
            Longitude = -122.4194,
            TimestampUtc = DateTime.UtcNow
        };
        var auditLogB = new AuditLog
        {
            Id = Guid.NewGuid(),
            TenantId = tenantBId,
            UserEmail = "admin@tenantb.com",
            Action = "ConfidentialAction",
            EntityName = "Asset"
        };

        db.Devices.Add(deviceB);
        db.DeviceLocations.Add(locationB);
        db.AuditLogs.Add(auditLogB);
        await db.SaveChangesAsync();

        // Switch to Tenant A
        context.SetTenant(tenantAId);
        context.SetUser(Guid.NewGuid(), "admin@tenanta.com", false, TenantRole.TenantAdmin);

        // Tenant A viewing latest locations sees nothing from Tenant B
        var locations = await dashAndLoc.GetLatestTenantDeviceLocationsAsync();
        locations.Should().BeEmpty();

        // Tenant A querying deviceB location history gets NotFoundException
        var actLoc = async () => await dashAndLoc.GetDeviceLocationHistoryAsync(deviceB.Id, 10);
        await actLoc.Should().ThrowAsync<NotFoundException>();

        // Tenant A reading audit logs sees zero records from Tenant B
        var logs = await dashAndLoc.GetTenantAuditLogsAsync(1, 50);
        logs.Should().BeEmpty();
    }

    [Fact]
    public async Task Employee_CsvExport_Never_Leaks_Other_Tenants()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Employee_CsvExport_Never_Leaks_Other_Tenants));
        var audit = new AuditService(db, context);
        var empService = new EmployeeService(db, context, audit);

        var tenantAId = Guid.NewGuid();
        var tenantBId = Guid.NewGuid();

        var empA = new Employee
        {
            Id = Guid.NewGuid(),
            TenantId = tenantAId,
            EmployeeCode = "EMP-A-100",
            FullName = "Tenant A Staff",
            OfficialEmail = "staff@tenanta.com",
            Designation = "Specialist",
            OfficeLocation = "Campus A"
        };
        var empB = new Employee
        {
            Id = Guid.NewGuid(),
            TenantId = tenantBId,
            EmployeeCode = "EMP-B-999",
            FullName = "Secret Tenant B Staff",
            OfficialEmail = "confidential@tenantb.com",
            Designation = "Director",
            OfficeLocation = "Campus B"
        };

        db.Employees.AddRange(empA, empB);
        await db.SaveChangesAsync();

        // Context: Tenant A
        context.SetTenant(tenantAId);
        context.SetUser(Guid.NewGuid(), "admin@tenanta.com", false, TenantRole.TenantAdmin);

        var csvBytes = await empService.ExportEmployeesCsvAsync();
        var csvString = System.Text.Encoding.UTF8.GetString(csvBytes);

        csvString.Should().Contain("staff@tenanta.com");
        csvString.Should().Contain("EMP-A-100");
        csvString.Should().NotContain("confidential@tenantb.com");
        csvString.Should().NotContain("EMP-B-999");
    }
}
