using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.DTOs;

public record EmployeeDto(
    Guid Id,
    string EmployeeCode,
    string FullName,
    string OfficialEmail,
    string Designation,
    Guid? DepartmentId,
    string? DepartmentName,
    Guid? ProjectId,
    string? ProjectName,
    string OfficeLocation,
    EmploymentStatus Status,
    string? PhoneNumber,
    int AssignedAssetsCount,
    string? Prefix = null,
    string? FirstName = null,
    string? MiddleName = null,
    string? LastName = null,
    string? BiometricId = null,
    DateTime? DateOfBirth = null,
    string? Gender = null,
    string? BloodGroup = null,
    string? Nationality = null,
    DateTime? DateOfJoining = null,
    string? EmploymentType = null,
    string? EmploymentStatusText = null,
    string? Company = null,
    string? BusinessUnit = null,
    string? SubDepartment = null,
    string? Region = null,
    string? Branch = null,
    string? SubBranch = null,
    string? JobRole = null,
    string? Level = null,
    string? SkillType = null,
    string? ReportingManagerName = null,
    string? FunctionalManagerName = null,
    DateTime? DateOfLeaving = null,
    DateTime? DateOfResignation = null,
    DateTime? DateOfSettlement = null,
    DateTime? DateOfConfirmation = null,
    string? EmployeeOtherStatusId = null,
    DateTime? OtherStatusDate = null,
    string? OtherStatusRemarks = null,
    string? ISDCode = null,
    string? EmployeeSeparationReason = null,
    string? OrganizationSeparationReason = null,
    string? SettlementSeparationReason = null,
    string? UniquePositionCode = null,
    string? OriginalUniquePositionCode = null,
    bool? ConsideredForFutureOpening = null,
    string? BlacklistReason = null,
    string? BlacklistComments = null
);

public record CreateEmployeeDto(
    string EmployeeCode,
    string FullName,
    string OfficialEmail,
    string Designation,
    Guid? DepartmentId,
    Guid? ProjectId,
    string OfficeLocation,
    string? PhoneNumber,
    string? Prefix = null,
    string? FirstName = null,
    string? MiddleName = null,
    string? LastName = null,
    string? BiometricId = null,
    DateTime? DateOfBirth = null,
    string? Gender = null,
    string? BloodGroup = null,
    string? Nationality = null,
    DateTime? DateOfJoining = null,
    string? EmploymentType = null,
    string? EmploymentStatusText = null,
    string? Company = null,
    string? BusinessUnit = null,
    string? DepartmentName = null,
    string? SubDepartment = null,
    string? Region = null,
    string? Branch = null,
    string? SubBranch = null,
    string? JobRole = null,
    string? Level = null,
    string? SkillType = null,
    string? ReportingManagerName = null,
    string? FunctionalManagerName = null,
    DateTime? DateOfLeaving = null,
    DateTime? DateOfResignation = null,
    DateTime? DateOfSettlement = null,
    DateTime? DateOfConfirmation = null,
    string? EmployeeOtherStatusId = null,
    DateTime? OtherStatusDate = null,
    string? OtherStatusRemarks = null,
    string? ISDCode = null,
    string? EmployeeSeparationReason = null,
    string? OrganizationSeparationReason = null,
    string? SettlementSeparationReason = null,
    string? UniquePositionCode = null,
    string? OriginalUniquePositionCode = null,
    bool? ConsideredForFutureOpening = null,
    string? BlacklistReason = null,
    string? BlacklistComments = null
);

public record UpdateEmployeeDto(
    string FullName,
    string Designation,
    Guid? DepartmentId,
    Guid? ProjectId,
    string OfficeLocation,
    EmploymentStatus Status,
    string? PhoneNumber,
    string? EmployeeCode = null,
    string? OfficialEmail = null,
    string? Prefix = null,
    string? FirstName = null,
    string? MiddleName = null,
    string? LastName = null,
    string? BiometricId = null,
    DateTime? DateOfBirth = null,
    string? Gender = null,
    string? BloodGroup = null,
    string? Nationality = null,
    DateTime? DateOfJoining = null,
    string? EmploymentType = null,
    string? EmploymentStatusText = null,
    string? Company = null,
    string? BusinessUnit = null,
    string? DepartmentName = null,
    string? SubDepartment = null,
    string? Region = null,
    string? Branch = null,
    string? SubBranch = null,
    string? JobRole = null,
    string? Level = null,
    string? SkillType = null,
    string? ReportingManagerName = null,
    string? FunctionalManagerName = null,
    DateTime? DateOfLeaving = null,
    DateTime? DateOfResignation = null,
    DateTime? DateOfSettlement = null,
    DateTime? DateOfConfirmation = null,
    string? EmployeeOtherStatusId = null,
    DateTime? OtherStatusDate = null,
    string? OtherStatusRemarks = null,
    string? ISDCode = null,
    string? EmployeeSeparationReason = null,
    string? OrganizationSeparationReason = null,
    string? SettlementSeparationReason = null,
    string? UniquePositionCode = null,
    string? OriginalUniquePositionCode = null,
    bool? ConsideredForFutureOpening = null,
    string? BlacklistReason = null,
    string? BlacklistComments = null
);

public record ChangeRequestReceiptDto(Guid Id, string Status, string Message);

public record ChangeApprovalRequestDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    string EntityType,
    Guid EntityId,
    string EntityDisplayName,
    string Action,
    string Status,
    string RequestedByEmail,
    DateTime RequestedAtUtc,
    string? CurrentDataJson,
    string? ProposedChangesJson
);

public record ReviewChangeRequestDto(bool Approve, string? Comment);

public record DeletedRecordDto(
    Guid Id,
    Guid TenantId,
    string TenantName,
    string EntityType,
    string DisplayName,
    DateTime? DeletedAtUtc
);

public record DepartmentDto(Guid Id, string Name, string Code, string? Description);
public record CreateDepartmentDto(string Name, string Code, string? Description);

public record ProjectDto(Guid Id, string Name, string Code, string? ClientName, string? Description);
public record CreateProjectDto(string Name, string Code, string? ClientName, string? Description);

public record AssetDto(
    Guid Id,
    string AssetId,
    string NormalizedHostname,
    string AssetType,
    string Manufacturer,
    string Model,
    string SerialNumber,
    Guid? EmployeeId,
    string? EmployeeName,
    string? EmployeeCode,
    Guid? ProjectId,
    string? ProjectName,
    AssetCondition Condition,
    AssetStatus Status,
    DateTime? PurchaseDate,
    DateTime? WarrantyExpiry,
    string? Remarks,
    string? AssetSubType,
    string? ConfigurationSpecification,
    string? Location,
    string? RackPosition,
    string? MACAddress,
    string? IPAddress,
    string? FirmwareVersion,
    string? SoftwareVersion,
    string? Capacity,
    string? PowerRating,
    string? PartNumber,
    string? Vendor,
    string? PurchaseOrderNumber,
    decimal? PurchaseCost,
    string? Currency,
    Guid? DeviceId,
    string? DeviceHostname,
    DeviceStatus? DeviceStatus,
    bool AssignmentPending = false,
    bool ReturnReported = false,
    AssetCondition? ReturnCondition = null,
    string? ReturnRemarks = null,
    DateTime? ReturnReportedAtUtc = null
);

public record CreateAssetDto(
    string AssetId,
    string AssetType,
    string Manufacturer,
    string Model,
    string SerialNumber,
    Guid? EmployeeId,
    Guid? ProjectId,
    AssetCondition Condition,
    AssetStatus Status,
    DateTime? PurchaseDate,
    DateTime? WarrantyExpiry,
    string? Remarks,
    string? AssetSubType = null,
    string? ConfigurationSpecification = null,
    string? Location = null,
    string? RackPosition = null,
    string? MACAddress = null,
    string? IPAddress = null,
    string? FirmwareVersion = null,
    string? SoftwareVersion = null,
    string? Capacity = null,
    string? PowerRating = null,
    string? PartNumber = null,
    string? Vendor = null,
    string? PurchaseOrderNumber = null,
    decimal? PurchaseCost = null,
    string? Currency = null
);

public record UpdateAssetDto(
    string AssetType,
    string Manufacturer,
    string Model,
    string SerialNumber,
    AssetCondition Condition,
    AssetStatus Status,
    DateTime? PurchaseDate,
    DateTime? WarrantyExpiry,
    string? Remarks,
    string? AssetSubType = null,
    string? ConfigurationSpecification = null,
    string? Location = null,
    string? RackPosition = null,
    string? MACAddress = null,
    string? IPAddress = null,
    string? FirmwareVersion = null,
    string? SoftwareVersion = null,
    string? Capacity = null,
    string? PowerRating = null,
    string? PartNumber = null,
    string? Vendor = null,
    string? PurchaseOrderNumber = null,
    decimal? PurchaseCost = null,
    string? Currency = null
);

public record AssignAssetDto(
    Guid EmployeeId,
    string? Remarks
);

public record ReturnAssetDto(
    string? Remarks
);

public record ConfirmAssetAssignmentRequest(string Token, bool Accepted);
public record SubmitAssetReturnRequest(string Token, AssetCondition Condition, string? Remarks);
public record AssetWorkflowResultDto(string Message);

public record AssetAssignmentHistoryDto(
    Guid Id,
    Guid AssetId,
    string AssetTag,
    Guid EmployeeId,
    string EmployeeName,
    string EmployeeCode,
    DateTime AssignedAtUtc,
    DateTime? ReturnedAtUtc,
    string? AssignedByUserName,
    string? ReturnedByUserName,
    string? Remarks,
    DateTime? AssignmentAcceptedAtUtc = null,
    DateTime? AssignmentDeclinedAtUtc = null,
    DateTime? ReturnReportedAtUtc = null,
    AssetCondition? ReturnCondition = null,
    string? ReturnRemarks = null
);

public record CsvImportResult(int TotalProcessed, int SuccessCount, int FailureCount, List<string> Errors);

public record AssetImportPreviewRowDto(
    int RowNumber,
    string AssetId,
    string AssetType,
    string Manufacturer,
    string Model,
    string SerialNumber,
    string? AssetSubType,
    string? ConfigurationSpecification,
    string? Location,
    string? RackPosition,
    string? MACAddress,
    string? IPAddress,
    string? FirmwareVersion,
    string? SoftwareVersion,
    string? Capacity,
    string? PowerRating,
    string? PartNumber,
    string? Vendor,
    string? PurchaseOrderNumber,
    string? PurchaseCost,
    string? Currency,
    string Condition,
    string Status,
    string? PurchaseDate,
    string? WarrantyExpiry,
    string? Remarks,
    bool IsValid,
    List<string> Errors
);

public record AssetImportPreviewDto(
    int TotalRows,
    int ValidRows,
    int InvalidRows,
    List<AssetImportPreviewRowDto> Rows
);

public record AssetImportResultDto(
    int ImportedCount
);
