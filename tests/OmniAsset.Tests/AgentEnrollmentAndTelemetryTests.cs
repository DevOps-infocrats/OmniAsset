using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Services;
using OmniAsset.Tests.TestHelpers;
using Xunit;

namespace OmniAsset.Tests;

public class AgentEnrollmentAndTelemetryTests
{
    [Fact]
    public async Task Complete_Device_Enrollment_And_Heartbeat_Lifecycle()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Complete_Device_Enrollment_And_Heartbeat_Lifecycle));
        var audit = new AuditService(db, context);
        var deviceServices = new DeviceAndMonitoringServices(db, context, audit);

        var tenantId = Guid.NewGuid();
        var tenant = new Tenant
        {
            Id = tenantId,
            TenantKey = "fiberforce-telecom",
            Name = "Fiberforce Telecom",
            DisplayName = "Fiberforce",
            Status = TenantStatus.Active
        };
        var settings = new TenantSettings
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            HeartbeatIntervalSeconds = 45,
            LocationPollingIntervalMinutes = 5,
            AllowIpGeolocationFallback = false
        };
        db.Tenants.Add(tenant);
        db.TenantSettings.Add(settings);
        await db.SaveChangesAsync();

        // 1. IT Administrator creates an enrollment invitation
        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "itadmin@fiberforce.com", false, TenantRole.TenantAdmin);

        var invitation = await deviceServices.CreateInvitationAsync(new CreateEnrollmentInvitationRequest(null, 24));
        invitation.Should().NotBeNull();
        invitation.EnrollmentToken.Should().NotBeNullOrWhiteSpace();
        invitation.Status.Should().Be(EnrollmentStatus.Pending);

        // 2. Generic Windows Agent runs enrollment command
        var enrollRequest = new AgentEnrollmentRequest(
            EnrollmentToken: invitation.EnrollmentToken,
            Hostname: "FF-FIELD-LAPTOP-01",
            OperatingSystem: "Microsoft Windows 11 Enterprise",
            OsVersion: "10.0.22631",
            OsBuild: "22631",
            Architecture: "x64",
            CpuName: "Intel(R) Core(TM) i7-1370P",
            CpuCores: 14,
            LogicalProcessors: 20,
            TotalRamBytes: 34359738368, // 32 GB
            DiskCapacityGb: 1024,
            DiskFreeSpaceGb: 650,
            PrimaryIpAddress: "192.168.1.120",
            MacAddress: "AA-BB-CC-DD-EE-FF",
            SystemSerialNumber: "FF-SN-998811",
            BiosVersion: "1.12.0",
            AgentVersion: "1.1.0",
            Drives:
            [
                new DeviceDriveDto("C:\\", 512_000_000_000, 128_000_000_000, "NTFS"),
                new DeviceDriveDto("D:\\", 512_000_000_000, 300_000_000_000, "NTFS")
            ],
            MemoryModules:
            [
                new DeviceMemoryModuleDto(17_179_869_184, 4800, "Example", "RAM-16G", "DIMM 1"),
                new DeviceMemoryModuleDto(17_179_869_184, 4800, "Example", "RAM-16G", "DIMM 2")
            ]
        );

        var enrollResponse = await deviceServices.EnrollAgentAsync(enrollRequest);
        enrollResponse.Should().NotBeNull();
        enrollResponse.DeviceId.Should().NotBeEmpty();
        enrollResponse.TenantId.Should().Be(tenantId);
        enrollResponse.DeviceSecret.Should().NotBeNullOrWhiteSpace();
        enrollResponse.HeartbeatIntervalSeconds.Should().Be(45);
        enrollResponse.LocationIntervalMinutes.Should().Be(5);
        enrollResponse.LocationReportingEnabled.Should().BeTrue();
        enrollResponse.AllowIpGeolocationFallback.Should().BeFalse();

        // Verify enrollment token is now burned / Enrolled and cannot be reused
        var actReuse = async () => await deviceServices.EnrollAgentAsync(enrollRequest);
        await actReuse.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*already been enrolled*");

        // 3. Agent submits recurring heartbeat
        var heartbeatRequest = new AgentHeartbeatRequest(
            TimestampUtc: DateTime.UtcNow,
            CpuUsagePercent: 18.5,
            RamUsagePercent: 42.0,
            DiskUsagePercent: 36.5,
            ActiveIpAddress: "192.168.1.120",
            UptimeSeconds: 7200,
            Location: new AgentLocationSample(DateTime.UtcNow, 37.7749, -122.4194, 25.0, LocationProvider.WindowsLocationApi),
            Inventory: new AgentInventoryUpdate(
                "FF-FIELD-LAPTOP-01",
                "Microsoft Windows 11 Enterprise",
                "10.0.22631",
                "22631",
                "x64",
                "Intel(R) Core(TM) i7-1370P",
                14,
                20,
                34359738368,
                512,
                120,
                "192.168.1.120",
                "AA-BB-CC-DD-EE-FF",
                "FF-SN-998811",
                "1.12.0",
                "1.1.0",
                DateTime.UtcNow.AddHours(-2),
                [new DeviceDriveDto("C:\\", 512_000_000_000, 120_000_000_000, "NTFS")],
                [new DeviceMemoryModuleDto(34_359_738_368, 4800, "Example", "RAM-32G", "DIMM 1")])
        );

        var hbResponse = await deviceServices.ProcessHeartbeatAsync(
            enrollResponse.DeviceId,
            enrollResponse.DeviceSecret,
            heartbeatRequest,
            "203.0.113.42"
        );

        hbResponse.Should().NotBeNull();
        hbResponse.Success.Should().BeTrue();
        hbResponse.NextHeartbeatIntervalSeconds.Should().Be(45);
        hbResponse.NextLocationIntervalMinutes.Should().Be(5);

        // Verify device in DB has updated status and telemetry
        var deviceInDb = await deviceServices.GetDeviceByIdAsync(enrollResponse.DeviceId);
        deviceInDb.Should().NotBeNull();
        deviceInDb.Status.Should().Be(DeviceStatus.Online);
        deviceInDb.Hostname.Should().Be("FF-FIELD-LAPTOP-01");
        deviceInDb.TotalRamGb.Should().Be(32.0);
        deviceInDb.RecentHeartbeats.Should().HaveCount(1);
        deviceInDb.RecentHeartbeats[0].CpuUsagePercent.Should().Be(18.5);
        deviceInDb.LatestLocation.Should().NotBeNull();
        deviceInDb.LatestLocation!.Latitude.Should().Be(37.7749);
        deviceInDb.LatestLocation.Provider.Should().Be(LocationProvider.WindowsLocationApi);
        deviceInDb.Drives.Should().ContainSingle();
        deviceInDb.Drives[0].FileSystem.Should().Be("NTFS");
        deviceInDb.Drives[0].TotalBytes.Should().Be(512_000_000_000);
        deviceInDb.MemoryModules.Should().ContainSingle();
        deviceInDb.MemoryModules[0].DeviceLocator.Should().Be("DIMM 1");
        deviceInDb.AgentVersion.Should().Be("1.1.0");
        deviceInDb.LastScanUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        var fallbackHeartbeat = heartbeatRequest with
        {
            Location = new AgentLocationSample(
                DateTime.UtcNow,
                40.7128,
                -74.0060,
                null,
                LocationProvider.IpGeolocationFallback)
        };
        await deviceServices.ProcessHeartbeatAsync(
            enrollResponse.DeviceId,
            enrollResponse.DeviceSecret,
            fallbackHeartbeat,
            "203.0.113.42");
        (await db.DeviceLocations.CountAsync()).Should().Be(1);

        var storedDevice = await db.Devices.FindAsync(enrollResponse.DeviceId);
        storedDevice!.LastHeartbeatUtc = DateTime.UtcNow.AddMinutes(-11);
        await db.SaveChangesAsync();
        var staleDevice = await deviceServices.GetDeviceByIdAsync(enrollResponse.DeviceId);
        staleDevice.Status.Should().Be(DeviceStatus.NeverSeen);
        (await deviceServices.GetDeviceCountAsync(null, DeviceStatus.NeverSeen)).Should().Be(1);

        // 4. Administrator revokes device in console
        await deviceServices.RevokeDeviceAsync(enrollResponse.DeviceId, "Lost device reported by employee");

        // Subsequent heartbeat must be rejected
        var actRevokedHb = async () => await deviceServices.ProcessHeartbeatAsync(
            enrollResponse.DeviceId,
            enrollResponse.DeviceSecret,
            heartbeatRequest,
            "203.0.113.42"
        );

        await actRevokedHb.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*revoked*");
    }
}
