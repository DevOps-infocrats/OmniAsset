using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Security;
using OmniAsset.Tests.TestHelpers;
using Xunit;

namespace OmniAsset.Tests;

public class InactivityLockTests
{
    private sealed class FakeAuditService : IAuditService
    {
        public Task LogTenantActivityAsync(string action, string entityName, string? entityId, object? oldValues = null, object? newValues = null)
            => Task.CompletedTask;

        public Task LogPlatformActivityAsync(string action, Guid? targetTenantId, string details)
            => Task.CompletedTask;
    }

    private static InactivityLockService CreateService(OmniAsset.Infrastructure.Data.AppDbContext db, TestTenantContext ctx, IOrgKeyProtector? protector = null)
        => new(db, ctx, protector ?? new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider()), new FakeAuditService());

    [Fact]
    public async Task DurationAndCutoffModes_WithDeviceOverride_EvaluateCorrectly()
    {
        var dbName = nameof(DurationAndCutoffModes_WithDeviceOverride_EvaluateCorrectly);
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var tenantId = Guid.NewGuid();
        ctx.SetTenant(tenantId, "acme");
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var now = DateTime.UtcNow;
        var d1 = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-DUR-DUE", OperatingSystem = "Windows 11 Pro", LastHeartbeatUtc = now.AddHours(-25) };
        var d2 = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-CUTOFF", OperatingSystem = "Windows 11 Pro", LastHeartbeatUtc = now.AddHours(-3) };
        db.Devices.AddRange(d1, d2);
        await db.SaveChangesAsync();

        var svc = CreateService(db, ctx);
        await svc.UpsertTenantPolicyAsync(new UpdateInactivityLockPolicyRequest(true, InactivityPolicyMode.Duration, MaxOfflineMinutes: 1440, CutoffAtUtc: null));

        // Override d2 with a past cutoff timestamp
        await svc.SetDeviceOverrideAsync(d2.Id, new UpdateInactivityLockPolicyRequest(true, InactivityPolicyMode.CutoffDateTime, MaxOfflineMinutes: null, CutoffAtUtc: now.AddHours(-1)));

        var list = await svc.GetMonitoredDevicesAsync(null, null);
        var row1 = list.Single(x => x.DeviceId == d1.Id);
        row1.HasDeviceOverride.Should().BeFalse();
        row1.Status.Should().Be(InactivityLockStatus.LockDue);

        var row2 = list.Single(x => x.DeviceId == d2.Id);
        row2.HasDeviceOverride.Should().BeTrue();
        row2.Status.Should().Be(InactivityLockStatus.LockDue);

        // Clear override -> falls back to Duration (24h), d2 is only 3h offline -> Active
        await svc.ClearDeviceOverrideAsync(d2.Id);
        var afterClear = (await svc.GetMonitoredDevicesAsync(null, null)).Single(x => x.DeviceId == d2.Id);
        afterClear.HasDeviceOverride.Should().BeFalse();
        afterClear.Status.Should().Be(InactivityLockStatus.Active);
    }

    [Fact]
    public async Task OfflineHmacKey_VerifiesOffline_AndRejectsReusedCounter()
    {
        var dbName = nameof(OfflineHmacKey_VerifiesOffline_AndRejectsReusedCounter);
        var (adminDb, adminCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        var tenantId = Guid.NewGuid();
        adminCtx.SetTenant(tenantId, "acme");
        adminCtx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var device = new Device { Id = Guid.NewGuid(), TenantId = tenantId, Hostname = "PC-KEY", OperatingSystem = "Windows 11 Pro" };
        adminDb.Devices.Add(device);
        await adminDb.SaveChangesAsync();

        var sharedProtector = new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider());
        var adminSvc = CreateService(adminDb, adminCtx, sharedProtector);

        // Agent syncs secret with null tenant context
        var (agentDb, agentCtx, _) = TestDbContextFactory.CreateInMemory(dbName);
        agentCtx.CurrentTenantId.Should().BeNull();
        agentCtx.IsPlatformAdmin.Should().BeFalse();
        var agentSvc = CreateService(agentDb, agentCtx, sharedProtector);

        var sync = await agentSvc.GetAgentSyncAsync(device);
        sync.UnlockSecret.Should().NotBeNullOrWhiteSpace();

        // Admin generates one-time key
        var generated = await adminSvc.GenerateUnlockKeyAsync(device.Id);
        generated.UnlockKey.Should().MatchRegex("^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$");

        // Agent verifies key offline
        InactivityLockService.VerifyOfflineUnlockKey(sync.UnlockSecret, device.Id, sync.MinAcceptedCounter, generated.UnlockKey, out var matched1).Should().BeTrue();
        matched1.Should().Be(generated.CounterUsed);

        // Replay rejection once minAcceptedCounter advances past matchedCounter
        var nextMinCounter = matched1 + 1;
        InactivityLockService.VerifyOfflineUnlockKey(sync.UnlockSecret, device.Id, nextMinCounter, generated.UnlockKey, out _).Should().BeFalse();

        // Agent reports unlock event when back online
        await agentSvc.ReportAgentEventAsync(device, new AgentInactivityLockEventRequest(false, matched1, DateTime.UtcNow, "Unlocked offline"));
        var history = await adminSvc.GetUnlockKeyHistoryAsync(device.Id);
        history.Should().ContainSingle(h => h.CounterUsed == matched1 && h.UnlockedAtUtc != null);
    }

    [Fact]
    public async Task TenantIsolation_BlocksCrossTenantKeyGenerationAndOverrides()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(TenantIsolation_BlocksCrossTenantKeyGenerationAndOverrides));
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        ctx.SetTenant(tenantA, "tenant-a");
        ctx.SetUser(Guid.NewGuid(), "admin@a.test", false, TenantRole.TenantAdmin);
        var devB = new Device { Id = Guid.NewGuid(), TenantId = tenantB, Hostname = "PC-B", OperatingSystem = "Windows 11 Pro" };
        db.Devices.Add(devB);
        await db.SaveChangesAsync();

        var svc = CreateService(db, ctx);
        var keyAct = async () => await svc.GenerateUnlockKeyAsync(devB.Id);
        await keyAct.Should().ThrowAsync<NotFoundException>();

        var ovAct = async () => await svc.SetDeviceOverrideAsync(devB.Id, new UpdateInactivityLockPolicyRequest(true, InactivityPolicyMode.Duration, 60, null));
        await ovAct.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task PolicyValidation_RejectsInvalidDurationOrMissingCutoff()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(PolicyValidation_RejectsInvalidDurationOrMissingCutoff));
        ctx.SetTenant(Guid.NewGuid(), "acme");
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);
        var svc = CreateService(db, ctx);

        var badDur = async () => await svc.UpsertTenantPolicyAsync(new UpdateInactivityLockPolicyRequest(true, InactivityPolicyMode.Duration, 0, null));
        await badDur.Should().ThrowAsync<ValidationException>();

        var badCutoff = async () => await svc.UpsertTenantPolicyAsync(new UpdateInactivityLockPolicyRequest(true, InactivityPolicyMode.CutoffDateTime, null, null));
        await badCutoff.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task GetAgentSyncAsync_ReturnsMaxConsumedCounterPlusOne()
    {
        var (db, ctx, _) = TestDbContextFactory.CreateInMemory(nameof(GetAgentSyncAsync_ReturnsMaxConsumedCounterPlusOne));
        var tenantId = Guid.NewGuid();
        var device = new Device
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Hostname = "PC-SYNC-COUNTER",
            SystemSerialNumber = "SN-SYNC-01",
            LastHeartbeatUtc = DateTime.UtcNow
        };
        db.Devices.Add(device);
        await db.SaveChangesAsync();

        ctx.SetTenant(tenantId, "acme");
        ctx.SetUser(Guid.NewGuid(), "admin@acme.test", false, TenantRole.TenantAdmin);

        var svc = new InactivityLockService(db, ctx, new DataProtectionOrgKeyProtector(new EphemeralDataProtectionProvider()), new FakeAuditService());

        // Initially no consumed keys -> MinAcceptedCounter == 1
        var initialSync = await svc.GetAgentSyncAsync(device);
        initialSync.MinAcceptedCounter.Should().Be(1);

        // Generate two keys (counter 1 and 2) and report counter 2 consumed
        var key1 = await svc.GenerateUnlockKeyAsync(device.Id);
        var key2 = await svc.GenerateUnlockKeyAsync(device.Id);
        key1.CounterUsed.Should().Be(1);
        key2.CounterUsed.Should().Be(2);

        await svc.ReportAgentEventAsync(device, new AgentInactivityLockEventRequest(false, 2, DateTime.UtcNow, "Unlocked offline"));

        // Clear tenant/user context to simulate device-authenticated sync
        ctx.SetTenant(Guid.Empty, null);
        ctx.SetUser(Guid.Empty, string.Empty, false, TenantRole.Viewer);

        var postUnlockSync = await svc.GetAgentSyncAsync(device);
        postUnlockSync.MinAcceptedCounter.Should().Be(3);
    }
}
