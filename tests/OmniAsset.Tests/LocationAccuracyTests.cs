using FluentAssertions;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Tests.TestHelpers;
using Xunit;

namespace OmniAsset.Tests;

public class LocationAccuracyTests
{
    private sealed class FakeAuditService : IAuditService
    {
        public Task LogTenantActivityAsync(string action, string entityName, string? entityId, object? oldValues = null, object? newValues = null)
            => Task.CompletedTask;

        public Task LogPlatformActivityAsync(string action, Guid? targetTenantId, string details)
            => Task.CompletedTask;
    }

    [Fact]
    public async Task Heartbeat_PreservesWindowsLocationAccuracy_AndMarksApproximateOnlyForIpFallback()
    {
        var (db, ctx, hasher) = TestDbContextFactory.CreateInMemory(nameof(Heartbeat_PreservesWindowsLocationAccuracy_AndMarksApproximateOnlyForIpFallback));
        var tenantId = Guid.NewGuid();
        ctx.SetTenant(tenantId, "loc");
        db.Tenants.Add(new Tenant { Id = tenantId, TenantKey = "loc", Name = "Loc Corp", DisplayName = "LOC", Status = TenantStatus.Active });
        db.TenantSettings.Add(new TenantSettings { Id = Guid.NewGuid(), TenantId = tenantId, PrimaryContactEmail = "a@loc.test", AllowIpGeolocationFallback = true });
        db.FeatureSettings.Add(new FeatureSettings { Id = Guid.NewGuid(), TenantId = tenantId, EnableLocationTracking = true });

        var rawSecret = "super-secret-device-key";
        var (hash, salt) = DeviceAndMonitoringServices.HashSecret(rawSecret);
        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "LOC-PC", OperatingSystem = "Windows 11 Pro" };
        db.Devices.Add(device);
        db.DeviceCredentials.Add(new DeviceCredential { Id = Guid.NewGuid(), TenantId = tenantId, DeviceId = device.Id, SecretHash = hash, Salt = salt });
        await db.SaveChangesAsync();

        var svc = new DeviceAndMonitoringServices(db, ctx, new FakeAuditService());

        // 1. Exact Windows Location API sample (35m accuracy)
        var hbExact = await svc.ProcessHeartbeatAsync(
            device.Id,
            rawSecret,
            new AgentHeartbeatRequest(
                DateTime.UtcNow, 10, 40, 50, "192.168.1.10", 600,
                new AgentLocationSample(DateTime.UtcNow, 28.6139, 77.2090, 35.5, LocationProvider.WindowsLocationApi)),
            "192.168.1.10");
        hbExact.Success.Should().BeTrue();
        hbExact.LocationReportingEnabled.Should().BeTrue();
        hbExact.AllowIpGeolocationFallback.Should().BeTrue();

        var exactRow = db.DeviceLocations.First(l => l.DeviceId == device.Id && l.Provider == LocationProvider.WindowsLocationApi);
        exactRow.AccuracyMeters.Should().Be(35.5);
        exactRow.IsApproximate.Should().BeFalse();

        // 2. IP Geolocation fallback sample
        await svc.ProcessHeartbeatAsync(
            device.Id,
            rawSecret,
            new AgentHeartbeatRequest(
                DateTime.UtcNow, 12, 42, 50, "192.168.1.10", 660,
                new AgentLocationSample(DateTime.UtcNow, 28.6000, 77.2000, null, LocationProvider.IpGeolocationFallback, "New Delhi", "India")),
            "192.168.1.10");

        var ipRow = db.DeviceLocations.First(l => l.DeviceId == device.Id && l.Provider == LocationProvider.IpGeolocationFallback);
        ipRow.AccuracyMeters.Should().BeNull();
        ipRow.IsApproximate.Should().BeTrue();
        ipRow.City.Should().Be("New Delhi");
    }

    [Fact]
    public async Task Heartbeat_PropagatesDisabledLocationAndDisabledIpFallbackFlags()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(Heartbeat_PropagatesDisabledLocationAndDisabledIpFallbackFlags));
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant { Id = tenantId, TenantKey = "loc2", Name = "Loc2", DisplayName = "LOC2", Status = TenantStatus.Active });
        db.TenantSettings.Add(new TenantSettings { Id = Guid.NewGuid(), TenantId = tenantId, PrimaryContactEmail = "a@loc2.test", AllowIpGeolocationFallback = false });
        db.FeatureSettings.Add(new FeatureSettings { Id = Guid.NewGuid(), TenantId = tenantId, EnableLocationTracking = false });

        var rawSecret = "secret-2";
        var (hash, salt) = DeviceAndMonitoringServices.HashSecret(rawSecret);
        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "LOC-PC2", OperatingSystem = "Windows 11 Pro" };
        db.Devices.Add(device);
        db.DeviceCredentials.Add(new DeviceCredential { Id = Guid.NewGuid(), TenantId = tenantId, DeviceId = device.Id, SecretHash = hash, Salt = salt });
        await db.SaveChangesAsync();

        var svc = new DeviceAndMonitoringServices(db, ctx, new FakeAuditService());
        var res = await svc.ProcessHeartbeatAsync(
            device.Id,
            rawSecret,
            new AgentHeartbeatRequest(DateTime.UtcNow, 5, 20, 30, "10.0.0.5", 100, null),
            "10.0.0.5");

        res.LocationReportingEnabled.Should().BeFalse();
        res.AllowIpGeolocationFallback.Should().BeFalse();
    }
}
