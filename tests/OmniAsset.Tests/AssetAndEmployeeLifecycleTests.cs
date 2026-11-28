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

public class AssetAndEmployeeLifecycleTests
{
    [Fact]
    public async Task Exact_AssetId_Preserved_And_Hostname_Normalized_Separately()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Exact_AssetId_Preserved_And_Hostname_Normalized_Separately));
        var audit = new AuditService(db, context);
        var notifier = new FakeAssetWorkflowNotifier();
        var assetService = new AssetService(db, context, audit, notifier);

        var tenantId = Guid.NewGuid();
        var tenant = new Tenant { Id = tenantId, TenantKey = "nexgen-labs", Name = "Nexgen Labs", DisplayName = "Nexgen" };
        var settings = new TenantSettings { Id = Guid.NewGuid(), TenantId = tenantId, AssetIdRegexPattern = @"^[A-Za-z0-9\-_/]+$" };
        db.Tenants.Add(tenant);
        db.TenantSettings.Add(settings);
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "admin@nexgen.com", false, TenantRole.TenantAdmin);

        var createDto = new CreateAssetDto(
            AssetId: "TIPL/BN3/13399", // Complex slash-formatted tag
            AssetType: "Laptop",
            Manufacturer: "Lenovo",
            Model: "ThinkPad T14s",
            SerialNumber: "PF-348911",
            EmployeeId: null,
            ProjectId: null,
            Condition: AssetCondition.New,
            Status: AssetStatus.InStock,
            PurchaseDate: DateTime.UtcNow.AddMonths(-3),
            WarrantyExpiry: DateTime.UtcNow.AddYears(3),
            Remarks: "Engineering executive machine"
        );

        var created = await assetService.CreateAssetAsync(createDto);

        // Verify exact AssetId is preserved intact
        created.AssetId.Should().Be("TIPL/BN3/13399");

        // Verify normalized hostname is Windows/DNS safe
        created.NormalizedHostname.Should().Be("TIPL-BN3-13399");
    }

    [Fact]
    public async Task Asset_Assignment_And_Return_Records_Audit_History()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Asset_Assignment_And_Return_Records_Audit_History));
        var audit = new AuditService(db, context);
        var notifier = new FakeAssetWorkflowNotifier();
        var assetService = new AssetService(db, context, audit, notifier);
        var empService = new EmployeeService(db, context, audit);

        var tenantId = Guid.NewGuid();
        var tenant = new Tenant { Id = tenantId, TenantKey = "corsis-systems", Name = "Corsis Systems", DisplayName = "Corsis" };
        var settings = new TenantSettings { Id = Guid.NewGuid(), TenantId = tenantId };
        db.Tenants.Add(tenant);
        db.TenantSettings.Add(settings);
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        var adminUserId = Guid.NewGuid();
        context.SetUser(adminUserId, "admin@corsis.com", false, TenantRole.TenantAdmin);

        // Create Employee
        var emp = await empService.CreateEmployeeAsync(new CreateEmployeeDto(
            EmployeeCode: "EMP-1001",
            FullName: "Sarah Connor",
            OfficialEmail: "sarah.connor@corsis.com",
            Designation: "Security Director",
            DepartmentId: null,
            ProjectId: null,
            OfficeLocation: "Main Lab",
            PhoneNumber: "+1-555-0199"
        ));

        // Create Asset
        var asset = await assetService.CreateAssetAsync(new CreateAssetDto(
            AssetId: "CRSS-LAP-042",
            AssetType: "Laptop",
            Manufacturer: "Dell",
            Model: "Precision 5570",
            SerialNumber: "DL-PREC-991",
            EmployeeId: null,
            ProjectId: null,
            Condition: AssetCondition.New,
            Status: AssetStatus.InStock,
            PurchaseDate: DateTime.UtcNow,
            WarrantyExpiry: DateTime.UtcNow.AddYears(2),
            Remarks: null
        ));

        asset.Status.Should().Be(AssetStatus.InStock);

        // Assign to Sarah
        var assigned = await assetService.AssignAssetAsync(asset.Id, new AssignAssetDto(emp.Id, "Deploying for field assignment"));
        assigned.Status.Should().Be(AssetStatus.InStock);
        assigned.EmployeeId.Should().BeNull();
        assigned.AssignmentPending.Should().BeTrue();
        notifier.AssignmentToken.Should().NotBeNullOrWhiteSpace();

        await assetService.ConfirmAssetAssignmentAsync(
            new ConfirmAssetAssignmentRequest(notifier.AssignmentToken!, Accepted: true));
        assigned = await assetService.GetAssetByIdAsync(asset.Id);
        assigned.Status.Should().Be(AssetStatus.Assigned);
        assigned.EmployeeId.Should().Be(emp.Id);
        assigned.EmployeeName.Should().Be("Sarah Connor");

        // Employee reports the returned condition; IT confirms after inspection.
        notifier.ReturnToken.Should().NotBeNullOrWhiteSpace();
        await assetService.SubmitAssetReturnReportAsync(
            new SubmitAssetReturnRequest(notifier.ReturnToken!, AssetCondition.Fair, "Returned upon mission completion"));
        var report = await assetService.GetAssetByIdAsync(asset.Id);
        report.ReturnReported.Should().BeTrue();
        report.ReturnCondition.Should().Be(AssetCondition.Fair);

        var returned = await assetService.ReturnAssetAsync(asset.Id, new ReturnAssetDto("Returned upon mission completion"));
        returned.Status.Should().Be(AssetStatus.InStock);
        returned.EmployeeId.Should().BeNull();
        returned.Condition.Should().Be(AssetCondition.Fair);

        // Check history trail
        var history = await assetService.GetAssignmentHistoryAsync(asset.Id);
        history.Should().HaveCount(1);
        history[0].EmployeeCode.Should().Be("EMP-1001");
        history[0].AssignedAtUtc.Should().BeBefore(DateTime.UtcNow.AddSeconds(1));
        history[0].ReturnedAtUtc.Should().NotBeNull();
        history[0].Remarks.Should().Contain("mission completion");
    }

    [Fact]
    public async Task Failed_Assignment_Email_Can_Be_Retried_Without_Duplicate_History()
    {
        var (db, context, _) = TestDbContextFactory.CreateInMemory(nameof(Failed_Assignment_Email_Can_Be_Retried_Without_Duplicate_History));
        var tenantId = Guid.NewGuid();
        var employeeId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var tenant = new Tenant { Id = tenantId, TenantKey = "retry-tenant", Name = "Retry Tenant", DisplayName = "Retry Tenant" };
        var employee = new Employee
        {
            Id = employeeId,
            TenantId = tenantId,
            EmployeeCode = "EMP-RETRY",
            FullName = "Retry Employee",
            OfficialEmail = "retry@example.com",
            Designation = "Engineer",
            OfficeLocation = "Office",
            Status = EmploymentStatus.Active
        };
        var asset = new Asset
        {
            Id = assetId,
            TenantId = tenantId,
            AssetId = "RETRY-001",
            NormalizedHostname = "RETRY-001",
            AssetType = "Laptop",
            Manufacturer = "Example",
            Model = "Model",
            SerialNumber = "SERIAL-001",
            Status = AssetStatus.InStock
        };
        db.Tenants.Add(tenant);
        db.Employees.Add(employee);
        db.Assets.Add(asset);
        await db.SaveChangesAsync();

        context.SetTenant(tenantId);
        context.SetUser(userId, "admin@example.com", false, TenantRole.TenantAdmin);
        var notifier = new FakeAssetWorkflowNotifier
        {
            AssignmentException = new EmailDeliveryException("SMTP unavailable.", new InvalidOperationException())
        };
        var service = new AssetService(db, context, new AuditService(db, context), notifier);
        var request = new AssignAssetDto(employeeId, "Retry workflow test");

        var failedAttempt = () => service.AssignAssetAsync(assetId, request);
        await failedAttempt.Should().ThrowAsync<EmailDeliveryException>();
        db.AssetAssignmentHistories.Should().BeEmpty();

        notifier.AssignmentException = null;
        var firstSuccessfulAttempt = await service.AssignAssetAsync(assetId, request);
        var firstToken = notifier.AssignmentToken;
        var firstTokenHash = db.AssetAssignmentHistories.Single().AssignmentConfirmationTokenHash;

        notifier.AssignmentException = new EmailDeliveryException("SMTP unavailable.", new InvalidOperationException());
        var failedResend = () => service.AssignAssetAsync(assetId, request);
        await failedResend.Should().ThrowAsync<EmailDeliveryException>();
        db.AssetAssignmentHistories.Single().AssignmentConfirmationTokenHash.Should().Be(firstTokenHash);

        notifier.AssignmentException = null;
        var retriedAttempt = await service.AssignAssetAsync(assetId, request);

        firstSuccessfulAttempt.AssignmentPending.Should().BeTrue();
        retriedAttempt.AssignmentPending.Should().BeTrue();
        notifier.AssignmentSendCount.Should().Be(4);
        notifier.AssignmentToken.Should().NotBe(firstToken);
        db.AssetAssignmentHistories.Should().ContainSingle();
    }

    [Fact]
    public async Task Duplicate_EmployeeCode_In_Same_Tenant_Is_Rejected()
    {
        var (db, context, hasher) = TestDbContextFactory.CreateInMemory(nameof(Duplicate_EmployeeCode_In_Same_Tenant_Is_Rejected));
        var audit = new AuditService(db, context);
        var empService = new EmployeeService(db, context, audit);

        var tenantId = Guid.NewGuid();
        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "admin@test.com", false, TenantRole.TenantAdmin);

        var empDto1 = new CreateEmployeeDto("EMP-001", "John Doe", "john@test.com", "Dev", null, null, "HQ", null);
        await empService.CreateEmployeeAsync(empDto1);

        var empDtoDuplicate = new CreateEmployeeDto("EMP-001", "Jane Doe", "jane@test.com", "Dev", null, null, "HQ", null);
        var act = async () => await empService.CreateEmployeeAsync(empDtoDuplicate);

        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("*already exists in this tenant*");
    }
}
