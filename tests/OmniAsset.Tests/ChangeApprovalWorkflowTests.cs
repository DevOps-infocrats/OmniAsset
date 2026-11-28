using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Services;
using OmniAsset.Tests.TestHelpers;

namespace OmniAsset.Tests;

public class ChangeApprovalWorkflowTests
{
    [Fact]
    public async Task ItExecutiveChange_IsReviewedBySameTenantManagerAndAppliedOnApproval()
    {
        var (db, context, _) = TestDbContextFactory.CreateInMemory(nameof(ItExecutiveChange_IsReviewedBySameTenantManagerAndAppliedOnApproval));
        var tenantId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var executiveId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            TenantKey = "manager-approval-tenant",
            Name = "Manager Approval Tenant",
            DisplayName = "Manager Approval Tenant"
        });
        db.Users.Add(new User
        {
            Id = executiveId,
            Email = "executive@example.com",
            FullName = "IT Executive",
            PasswordHash = "hashed-password"
        });
        db.TenantUserMemberships.Add(new TenantUserMembership
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = executiveId,
            Role = TenantRole.ItExecutive,
            IsActive = true
        });
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        context.SetUser(managerId, "manager@example.com", false, TenantRole.ItManager);
        var audit = new AuditService(db, context);
        var employeeService = new EmployeeService(db, context, audit);
        var assetService = new AssetService(db, context, audit, new FakeAssetWorkflowNotifier());
        var approvalService = new ChangeApprovalService(db, context, assetService, employeeService, audit);
        var employee = await employeeService.CreateEmployeeAsync(new CreateEmployeeDto(
            "EMP-MGR-01", "Ananya Sharma", "ananya@example.com", "Engineer", null, null, "Delhi", null));

        context.SetUser(executiveId, "executive@example.com", false, TenantRole.ItExecutive);
        var receipt = await approvalService.RequestEmployeeUpdateAsync(employee.Id, new UpdateEmployeeDto(
            "Ananya Sharma", "Senior Engineer", null, null, "Delhi", EmploymentStatus.Active, null));
        receipt.Message.Should().Contain("IT Manager");
        (await employeeService.GetEmployeeByIdAsync(employee.Id)).Designation.Should().Be("Engineer");

        context.SetUser(managerId, "manager@example.com", false, TenantRole.ItManager);
        var pending = await approvalService.GetPendingRequestsAsync();
        pending.Should().ContainSingle(request => request.Id == receipt.Id);
        var reviewed = await approvalService.ReviewRequestAsync(receipt.Id, new ReviewChangeRequestDto(true, null));

        reviewed.Status.Should().Be("Approved");
        (await employeeService.GetEmployeeByIdAsync(employee.Id)).Designation.Should().Be("Senior Engineer");
    }

    [Fact]
    public async Task EmployeeEdit_IsNotAppliedUntilPlatformAdminApprovesIt()
    {
        var (db, context, _) = TestDbContextFactory.CreateInMemory(nameof(EmployeeEdit_IsNotAppliedUntilPlatformAdminApprovesIt));
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            TenantKey = "approval-tenant",
            Name = "Approval Tenant",
            DisplayName = "Approval Tenant"
        });
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "hr@example.com", false, TenantRole.Hr);
        var audit = new AuditService(db, context);
        var employeeService = new EmployeeService(db, context, audit);
        var assetService = new AssetService(db, context, audit, new FakeAssetWorkflowNotifier());
        var approvalService = new ChangeApprovalService(db, context, assetService, employeeService, audit);

        var employee = await employeeService.CreateEmployeeAsync(new CreateEmployeeDto(
            "EMP-APP-01", "Priya Kumar", "priya@example.com", "Engineer", null, null, "Delhi", null,
            FirstName: "Priya", LastName: "Kumar"));

        var receipt = await approvalService.RequestEmployeeUpdateAsync(employee.Id, new UpdateEmployeeDto(
            "Priya Kumar", "Senior Engineer", null, null, "Delhi", EmploymentStatus.Active, null));

        receipt.Status.Should().Be("Pending");
        (await employeeService.GetEmployeeByIdAsync(employee.Id)).Designation.Should().Be("Engineer");

        context.CurrentTenantId = null;
        context.CurrentTenantKey = null;
        context.SetUser(Guid.NewGuid(), "platform@example.com", true);
        var reviewed = await approvalService.ReviewRequestAsync(receipt.Id, new ReviewChangeRequestDto(true, null));

        reviewed.Status.Should().Be("Approved");
        (await employeeService.GetEmployeeByIdAsync(employee.Id)).Designation.Should().Be("Senior Engineer");

        context.SetUser(Guid.NewGuid(), "hr@example.com", false, TenantRole.Hr);
        var rejectedRequest = await approvalService.RequestEmployeeUpdateAsync(employee.Id, new UpdateEmployeeDto(
            "Priya Kumar", "Director", null, null, "Delhi", EmploymentStatus.Active, null));
        context.SetUser(Guid.NewGuid(), "platform@example.com", true);
        await approvalService.ReviewRequestAsync(rejectedRequest.Id, new ReviewChangeRequestDto(false, "Please verify the proposed role."));

        (await employeeService.GetEmployeeByIdAsync(employee.Id)).Designation.Should().Be("Senior Engineer");
    }

    [Fact]
    public async Task ApprovedAssetDelete_IsSoftDeletedAndCanBeRestored()
    {
        var (db, context, _) = TestDbContextFactory.CreateInMemory(nameof(ApprovedAssetDelete_IsSoftDeletedAndCanBeRestored));
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            TenantKey = "asset-approval-tenant",
            Name = "Asset Approval Tenant",
            DisplayName = "Asset Approval Tenant"
        });
        var asset = new Asset
        {
            TenantId = tenantId,
            AssetId = "ASSET-APP-01",
            NormalizedHostname = "ASSET-APP-01",
            AssetType = "Router",
            Manufacturer = "Example",
            Model = "R1",
            SerialNumber = "SN-APP-01"
        };
        db.Assets.Add(asset);
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "it@example.com", false, TenantRole.ItManager);
        var audit = new AuditService(db, context);
        var assetService = new AssetService(db, context, audit, new FakeAssetWorkflowNotifier());
        var employeeService = new EmployeeService(db, context, audit);
        var approvalService = new ChangeApprovalService(db, context, assetService, employeeService, audit);

        var receipt = await approvalService.RequestAssetDeleteAsync(asset.Id);
        receipt.Status.Should().Be("Pending");
        (await db.Assets.FirstOrDefaultAsync(item => item.Id == asset.Id)).Should().NotBeNull();

        context.CurrentTenantId = null;
        context.CurrentTenantKey = null;
        context.SetUser(Guid.NewGuid(), "platform@example.com", true);
        await approvalService.ReviewRequestAsync(receipt.Id, new ReviewChangeRequestDto(true, null));

        (await db.Assets.FirstOrDefaultAsync(item => item.Id == asset.Id)).Should().BeNull();
        (await db.Assets.IgnoreQueryFilters().FirstAsync(item => item.Id == asset.Id)).IsDeleted.Should().BeTrue();

        var deleted = await approvalService.GetDeletedRecordsAsync();
        deleted.Should().ContainSingle(record => record.Id == asset.Id && record.EntityType == "Asset");
        await approvalService.RestoreDeletedRecordAsync("Asset", asset.Id);

        (await db.Assets.FirstAsync(item => item.Id == asset.Id)).IsDeleted.Should().BeFalse();
    }
}
