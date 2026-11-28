using FluentAssertions;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Services;
using OmniAsset.Tests.TestHelpers;

namespace OmniAsset.Tests;

public class TenantTeamManagementTests
{
    [Fact]
    public async Task TenantManager_CanAddExecutiveAndHelpdeskButCannotPromoteMembers()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(TenantManager_CanAddExecutiveAndHelpdeskButCannotPromoteMembers));
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            TenantKey = "team-tenant",
            Name = "Team Tenant",
            DisplayName = "Team Tenant"
        });
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "manager@example.com", false, TenantRole.TenantAdmin);
        var service = new TenantService(db, hasher, new AuditService(db, context), context);

        var executive = await service.AddTenantTeamMemberAsync(new AddTenantTeamMemberRequest(
            "exec@example.com", "IT Executive", "InitialPass123!", TenantRole.ItExecutive));
        var helpdesk = await service.AddTenantTeamMemberAsync(new AddTenantTeamMemberRequest(
            "helpdesk@example.com", "Helpdesk User", "InitialPass123!", TenantRole.ItSupport));

        executive.Role.Should().Be(TenantRole.ItExecutive);
        helpdesk.Role.Should().Be(TenantRole.ItSupport);
        (await service.GetCurrentTenantTeamAsync()).Should().HaveCount(2);

        var promotion = () => service.AddTenantTeamMemberAsync(new AddTenantTeamMemberRequest(
            "promote@example.com", "Unauthorized Manager", "InitialPass123!", TenantRole.ItManager));
        await promotion.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Executive_CannotManageOrganizationTeam()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Executive_CannotManageOrganizationTeam));
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            TenantKey = "restricted-team-tenant",
            Name = "Restricted Team Tenant",
            DisplayName = "Restricted Team Tenant"
        });
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "exec@example.com", false, TenantRole.ItExecutive);
        var service = new TenantService(db, hasher, new AuditService(db, context), context);

        var getTeam = () => service.GetCurrentTenantTeamAsync();
        await getTeam.Should().ThrowAsync<TenantIsolationException>();
    }
}
