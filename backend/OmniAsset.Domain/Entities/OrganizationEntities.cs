using OmniAsset.Domain.Common;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Domain.Entities;

public class Department : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }

    public ICollection<Employee> Employees { get; set; } = new List<Employee>();
}

public class Project : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? ClientName { get; set; }
    public string? Description { get; set; }

    public ICollection<Employee> Employees { get; set; } = new List<Employee>();
    public ICollection<Asset> Assets { get; set; } = new List<Asset>();
}

public class Employee : BaseEntity, ITenantScoped
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string OfficialEmail { get; set; } = string.Empty;
    public string Designation { get; set; } = string.Empty;
    public string? Prefix { get; set; }
    public string? FirstName { get; set; }
    public string? MiddleName { get; set; }
    public string? LastName { get; set; }
    public string? BiometricId { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public string? BloodGroup { get; set; }
    public string? Nationality { get; set; }
    public DateTime? DateOfJoining { get; set; }
    public string? EmploymentType { get; set; }
    public string? EmploymentStatusText { get; set; }
    public string? Company { get; set; }
    public string? BusinessUnit { get; set; }
    public string? DepartmentName { get; set; }
    public string? SubDepartment { get; set; }
    public string? Region { get; set; }
    public string? Branch { get; set; }
    public string? SubBranch { get; set; }
    public string? JobRole { get; set; }
    public string? Level { get; set; }
    public string? SkillType { get; set; }
    public string? ReportingManagerName { get; set; }
    public string? FunctionalManagerName { get; set; }
    public DateTime? DateOfLeaving { get; set; }
    public DateTime? DateOfResignation { get; set; }
    public DateTime? DateOfSettlement { get; set; }
    public DateTime? DateOfConfirmation { get; set; }
    public string? EmployeeOtherStatusId { get; set; }
    public DateTime? OtherStatusDate { get; set; }
    public string? OtherStatusRemarks { get; set; }
    public string? ISDCode { get; set; }
    public string? EmployeeSeparationReason { get; set; }
    public string? OrganizationSeparationReason { get; set; }
    public string? SettlementSeparationReason { get; set; }
    public string? UniquePositionCode { get; set; }
    public string? OriginalUniquePositionCode { get; set; }
    public bool? ConsideredForFutureOpening { get; set; }
    public string? BlacklistReason { get; set; }
    public string? BlacklistComments { get; set; }
    
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }

    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }

    public string OfficeLocation { get; set; } = string.Empty;
    public EmploymentStatus Status { get; set; } = EmploymentStatus.Active;
    
    public Guid? ReportingManagerId { get; set; }
    public Employee? ReportingManager { get; set; }

    public string? PhoneNumber { get; set; }

    public ICollection<Asset> AssignedAssets { get; set; } = new List<Asset>();
    public ICollection<AssetAssignmentHistory> AssignmentHistories { get; set; } = new List<AssetAssignmentHistory>();
}
