using System.Text;
using FluentAssertions;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Services;
using OmniAsset.Tests.TestHelpers;

namespace OmniAsset.Tests;

public class EmployeeHrProfileTests
{
    [Fact]
    public async Task ManualEmployeeCreation_PersistsHrProfileFields()
    {
        var (db, context, _) = TestDbContextFactory.CreateInMemory(nameof(ManualEmployeeCreation_PersistsHrProfileFields));
        var tenantId = Guid.NewGuid();
        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "hr@example.com", false, TenantRole.Hr);

        var service = new EmployeeService(db, context, new AuditService(db, context));
        var employee = await service.CreateEmployeeAsync(new CreateEmployeeDto(
            "EMP-HR-01", "Ms. Priya Kumar", "priya@example.com", "Network Engineer", null, null, "Delhi / Central", "+91",
            Prefix: "Ms.",
            FirstName: "Priya",
            LastName: "Kumar",
            BiometricId: "BIO-101",
            DateOfBirth: new DateTime(1993, 4, 12),
            Gender: "Female",
            BloodGroup: "O+",
            Nationality: "Indian",
            DateOfJoining: new DateTime(2020, 3, 5),
            EmploymentType: "Permanent",
            EmploymentStatusText: "On Leave",
            Company: "Example Corp",
            BusinessUnit: "Networks",
            DepartmentName: "Telecom",
            Branch: "Delhi",
            SubBranch: "Central",
            ReportingManagerName: "A. Manager",
            FunctionalManagerName: "B. Manager",
            ConsideredForFutureOpening: true,
            BlacklistComments: "Reviewed, no restrictions"
        ));

        employee.FullName.Should().Be("Ms. Priya Kumar");
        employee.BiometricId.Should().Be("BIO-101");
        employee.DateOfBirth.Should().Be(new DateTime(1993, 4, 12));
        employee.EmploymentStatusText.Should().Be("On Leave");
        employee.Status.Should().Be(EmploymentStatus.OnLeave);
        employee.BusinessUnit.Should().Be("Networks");
        employee.DepartmentName.Should().Be("Telecom");
        employee.ConsideredForFutureOpening.Should().BeTrue();
        employee.BlacklistComments.Should().Be("Reviewed, no restrictions");
    }

    [Fact]
    public async Task EmployeeCsv_ImportsQuotedHrFields_AndExportsAllRequestedColumns()
    {
        var (db, context, _) = TestDbContextFactory.CreateInMemory(nameof(EmployeeCsv_ImportsQuotedHrFields_AndExportsAllRequestedColumns));
        var tenantId = Guid.NewGuid();
        context.SetTenant(tenantId);
        context.SetUser(Guid.NewGuid(), "hr@example.com", false, TenantRole.Hr);

        var service = new EmployeeService(db, context, new AuditService(db, context));
        var csv = string.Join(Environment.NewLine,
        [
            "Prefix,First name,Middle name,Last name,Employee Code,Work email,Mobile number,Date of birth,Employment status,Department,Considered for future opening,Blacklist comments",
            "Dr.,Riya,\"M, Q\",Shah,EMP-HR-02,riya@example.com,9876543210,1995-04-02,On Leave,Telecom,Yes,\"Reviewed \"\"again\"\"\""
        ]);
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));

        var result = await service.ImportEmployeesCsvAsync(stream);

        result.SuccessCount.Should().Be(1);
        result.FailureCount.Should().Be(0);
        var employee = (await service.GetEmployeesAsync(null, null, null, null, 1, 10)).Single();
        employee.FullName.Should().Be("Dr. Riya M, Q Shah");
        employee.MiddleName.Should().Be("M, Q");
        employee.DateOfBirth.Should().Be(new DateTime(1995, 4, 2));
        employee.DepartmentName.Should().Be("Telecom");
        employee.ConsideredForFutureOpening.Should().BeTrue();
        employee.BlacklistComments.Should().Be("Reviewed \"again\"");

        var exportedCsv = Encoding.UTF8.GetString(await service.ExportEmployeesCsvAsync());
        exportedCsv.Should().Contain("\"Reviewed \"\"again\"\"\"");

        var template = Encoding.UTF8.GetString(service.GetEmployeeCsvTemplate()).TrimEnd('\r', '\n');
        template.Split(',').Should().HaveCount(46);
        template.Should().Contain("\"Employee Code\"").And.Contain("\"Considered for future opening\"").And.Contain("\"Blacklist comments\"");
    }
}
