using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface IChangeApprovalService
{
    Task<ChangeRequestReceiptDto> RequestAssetUpdateAsync(Guid id, UpdateAssetDto dto);
    Task<ChangeRequestReceiptDto> RequestAssetDeleteAsync(Guid id);
    Task<ChangeRequestReceiptDto> RequestEmployeeUpdateAsync(Guid id, UpdateEmployeeDto dto);
    Task<ChangeRequestReceiptDto> RequestEmployeeDeleteAsync(Guid id);
    Task<List<ChangeApprovalRequestDto>> GetPendingRequestsAsync();
    Task<ChangeApprovalRequestDto> ReviewRequestAsync(Guid id, ReviewChangeRequestDto decision);
    Task<List<DeletedRecordDto>> GetDeletedRecordsAsync();
    Task RestoreDeletedRecordAsync(string entityType, Guid id);
}

public sealed class ChangeApprovalService : IChangeApprovalService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IAssetService _assetService;
    private readonly IEmployeeService _employeeService;
    private readonly IAuditService _auditService;

    public ChangeApprovalService(
        IAppDbContext db,
        ITenantContext tenantContext,
        IAssetService assetService,
        IEmployeeService employeeService,
        IAuditService auditService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _assetService = assetService;
        _employeeService = employeeService;
        _auditService = auditService;
    }

    public async Task<ChangeRequestReceiptDto> RequestAssetUpdateAsync(Guid id, UpdateAssetDto dto)
    {
        var tenantId = RequireTenantId();
        var asset = await _db.Assets.FirstOrDefaultAsync(item => item.Id == id && item.TenantId == tenantId);
        if (asset is null)
            throw new NotFoundException(nameof(Asset), id);

        return await CreateRequestAsync("Asset", id, asset.AssetId, "Edit", new
        {
            asset.AssetId,
            asset.AssetType,
            asset.Manufacturer,
            asset.Model,
            asset.SerialNumber,
            asset.Condition,
            asset.Status,
            asset.PurchaseDate,
            asset.WarrantyExpiry,
            asset.Remarks,
            asset.AssetSubType,
            asset.ConfigurationSpecification,
            asset.Location,
            asset.RackPosition,
            asset.MACAddress,
            asset.IPAddress,
            asset.FirmwareVersion,
            asset.SoftwareVersion,
            asset.Capacity,
            asset.PowerRating,
            asset.PartNumber,
            asset.Vendor,
            asset.PurchaseOrderNumber,
            asset.PurchaseCost,
            asset.Currency
        }, dto);
    }

    public async Task<ChangeRequestReceiptDto> RequestAssetDeleteAsync(Guid id)
    {
        var tenantId = RequireTenantId();
        var asset = await _db.Assets.FirstOrDefaultAsync(item => item.Id == id && item.TenantId == tenantId);
        if (asset is null)
            throw new NotFoundException(nameof(Asset), id);

        return await CreateRequestAsync("Asset", id, asset.AssetId, "Delete", new
        {
            asset.AssetId,
            asset.AssetType,
            asset.Manufacturer,
            asset.Model,
            asset.SerialNumber,
            asset.Status
        }, null);
    }

    public async Task<ChangeRequestReceiptDto> RequestEmployeeUpdateAsync(Guid id, UpdateEmployeeDto dto)
    {
        var tenantId = RequireTenantId();
        var employee = await _db.Employees.FirstOrDefaultAsync(item => item.Id == id && item.TenantId == tenantId);
        if (employee is null)
            throw new NotFoundException(nameof(Employee), id);

        return await CreateRequestAsync("Employee", id, $"{employee.EmployeeCode} - {employee.FullName}", "Edit", new
        {
            employee.EmployeeCode,
            employee.FullName,
            employee.OfficialEmail,
            employee.Designation,
            employee.DepartmentId,
            employee.ProjectId,
            employee.OfficeLocation,
            employee.Status,
            employee.PhoneNumber,
            employee.Prefix,
            employee.FirstName,
            employee.MiddleName,
            employee.LastName,
            employee.BiometricId,
            employee.DateOfBirth,
            employee.Gender,
            employee.BloodGroup,
            employee.Nationality,
            employee.DateOfJoining,
            employee.EmploymentType,
            employee.EmploymentStatusText,
            employee.Company,
            employee.BusinessUnit,
            employee.DepartmentName,
            employee.SubDepartment,
            employee.Region,
            employee.Branch,
            employee.SubBranch,
            employee.JobRole,
            employee.Level,
            employee.SkillType,
            employee.ReportingManagerName,
            employee.FunctionalManagerName,
            employee.DateOfLeaving,
            employee.DateOfResignation,
            employee.DateOfSettlement,
            employee.DateOfConfirmation,
            employee.EmployeeOtherStatusId,
            employee.OtherStatusDate,
            employee.OtherStatusRemarks,
            employee.ISDCode,
            employee.EmployeeSeparationReason,
            employee.OrganizationSeparationReason,
            employee.SettlementSeparationReason,
            employee.UniquePositionCode,
            employee.OriginalUniquePositionCode,
            employee.ConsideredForFutureOpening,
            employee.BlacklistReason,
            employee.BlacklistComments
        }, dto);
    }

    public async Task<ChangeRequestReceiptDto> RequestEmployeeDeleteAsync(Guid id)
    {
        var tenantId = RequireTenantId();
        var employee = await _db.Employees.FirstOrDefaultAsync(item => item.Id == id && item.TenantId == tenantId);
        if (employee is null)
            throw new NotFoundException(nameof(Employee), id);

        return await CreateRequestAsync("Employee", id, $"{employee.EmployeeCode} - {employee.FullName}", "Delete", new
        {
            employee.EmployeeCode,
            employee.FullName,
            employee.OfficialEmail,
            employee.Designation,
            employee.Status
        }, null);
    }

    public async Task<List<ChangeApprovalRequestDto>> GetPendingRequestsAsync()
    {
        var staffRoles = new[] { TenantRole.ItExecutive, TenantRole.ItSupport };
        var query = _db.ChangeApprovalRequests
            .Include(request => request.Tenant)
            .Where(request => request.Status == "Pending");

        if (_tenantContext.IsPlatformAdmin)
        {
            query = query.Where(request => !_db.TenantUserMemberships.IgnoreQueryFilters().Any(membership =>
                membership.TenantId == request.TenantId
                && membership.UserId == request.RequestedByUserId
                && staffRoles.Contains(membership.Role)));
        }
        else
        {
            var tenantId = RequireTenantManager();
            query = query.Where(request =>
                request.TenantId == tenantId
                && _db.TenantUserMemberships.IgnoreQueryFilters().Any(membership =>
                    membership.TenantId == tenantId
                    && membership.UserId == request.RequestedByUserId
                    && staffRoles.Contains(membership.Role)));
        }

        var requests = await query
            .OrderBy(request => request.CreatedAtUtc)
            .ToListAsync();

        return requests.Select(MapRequest).ToList();
    }

    public async Task<ChangeApprovalRequestDto> ReviewRequestAsync(Guid id, ReviewChangeRequestDto decision)
    {
        var isPlatformAdmin = _tenantContext.IsPlatformAdmin;
        Guid? managerTenantId = isPlatformAdmin ? null : RequireTenantManager();
        var request = await _db.ChangeApprovalRequests
            .Include(item => item.Tenant)
            .FirstOrDefaultAsync(item => item.Id == id);
        if (request is null)
            throw new NotFoundException(nameof(ChangeApprovalRequest), id);
        if (managerTenantId.HasValue)
        {
            if (request.TenantId != managerTenantId.Value)
                throw new TenantIsolationException("IT Managers can review requests only for their own organization.");

            var isExecutiveOrHelpdeskRequest = await _db.TenantUserMemberships.IgnoreQueryFilters()
                .AnyAsync(membership =>
                    membership.TenantId == managerTenantId.Value
                    && membership.UserId == request.RequestedByUserId
                    && (membership.Role == TenantRole.ItExecutive || membership.Role == TenantRole.ItSupport));
            if (!isExecutiveOrHelpdeskRequest)
                throw new TenantIsolationException("This request is not awaiting IT Manager approval.");
        }
        if (request.Status != "Pending")
            throw new ConflictException("This change request has already been reviewed.");

        if (decision.Approve)
        {
            _tenantContext.SetTenant(request.TenantId, request.Tenant.TenantKey);
            await ApplyApprovedRequestAsync(request);
            request.Status = "Approved";
        }
        else
        {
            request.Status = "Rejected";
        }

        request.ReviewedByUserId = _tenantContext.CurrentUserId;
        request.ReviewedByEmail = _tenantContext.CurrentUserEmail;
        request.ReviewedAtUtc = DateTime.UtcNow;
        request.ReviewComment = string.IsNullOrWhiteSpace(decision.Comment) ? null : decision.Comment.Trim();

        await _db.SaveChangesAsync();
        if (isPlatformAdmin)
        {
            await _auditService.LogPlatformActivityAsync(
                decision.Approve ? "ApproveChangeRequest" : "RejectChangeRequest",
                request.TenantId,
                $"{request.EntityType} {request.Action} request for '{request.EntityDisplayName}' was {request.Status.ToLowerInvariant()}.");
        }
        else
        {
            await _auditService.LogTenantActivityAsync(
                decision.Approve ? "ApproveChangeRequest" : "RejectChangeRequest",
                nameof(ChangeApprovalRequest),
                request.Id.ToString(),
                null,
                new { request.EntityType, request.Action, request.EntityDisplayName, request.Status });
        }

        return MapRequest(request);
    }

    public async Task<List<DeletedRecordDto>> GetDeletedRecordsAsync()
    {
        RequirePlatformAdmin();
        var assets = await _db.Assets.IgnoreQueryFilters()
            .Where(asset => asset.IsDeleted)
            .Select(asset => new { asset.Id, asset.TenantId, asset.AssetId, asset.DeletedAtUtc })
            .ToListAsync();
        var employees = await _db.Employees.IgnoreQueryFilters()
            .Where(employee => employee.IsDeleted)
            .Select(employee => new
            {
                employee.Id,
                employee.TenantId,
                employee.EmployeeCode,
                employee.FullName,
                employee.DeletedAtUtc
            })
            .ToListAsync();

        var tenantIds = assets.Select(asset => asset.TenantId)
            .Concat(employees.Select(employee => employee.TenantId))
            .Distinct()
            .ToList();
        var tenantNames = await _db.Tenants
            .Where(tenant => tenantIds.Contains(tenant.Id))
            .ToDictionaryAsync(tenant => tenant.Id, tenant => tenant.DisplayName);

        return assets.Select(asset => new DeletedRecordDto(
                asset.Id, asset.TenantId, tenantNames.GetValueOrDefault(asset.TenantId, "Unknown tenant"),
                "Asset", asset.AssetId, asset.DeletedAtUtc))
            .Concat(employees.Select(employee => new DeletedRecordDto(
                employee.Id, employee.TenantId, tenantNames.GetValueOrDefault(employee.TenantId, "Unknown tenant"), "Employee",
                $"{employee.EmployeeCode} - {employee.FullName}", employee.DeletedAtUtc)))
            .OrderByDescending(record => record.DeletedAtUtc)
            .ToList();
    }

    public async Task RestoreDeletedRecordAsync(string entityType, Guid id)
    {
        RequirePlatformAdmin();
        switch (entityType.Trim().ToLowerInvariant())
        {
            case "asset":
            {
                var asset = await _db.Assets.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(item => item.Id == id && item.IsDeleted);
                if (asset is null)
                    throw new NotFoundException(nameof(Asset), id);
                asset.IsDeleted = false;
                asset.DeletedAtUtc = null;
                asset.UpdatedAtUtc = DateTime.UtcNow;
                await _db.SaveChangesAsync();
                await _auditService.LogPlatformActivityAsync("RestoreAsset", asset.TenantId, $"Restored asset '{asset.AssetId}'.");
                return;
            }
            case "employee":
            {
                var employee = await _db.Employees.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(item => item.Id == id && item.IsDeleted);
                if (employee is null)
                    throw new NotFoundException(nameof(Employee), id);
                employee.IsDeleted = false;
                employee.DeletedAtUtc = null;
                employee.UpdatedAtUtc = DateTime.UtcNow;
                await _db.SaveChangesAsync();
                await _auditService.LogPlatformActivityAsync(
                    "RestoreEmployee", employee.TenantId, $"Restored employee '{employee.EmployeeCode} - {employee.FullName}'.");
                return;
            }
            default:
                throw new ValidationException("Only asset and employee records can be restored.");
        }
    }

    private async Task<ChangeRequestReceiptDto> CreateRequestAsync(
        string entityType,
        Guid entityId,
        string displayName,
        string action,
        object currentData,
        object? proposedChanges)
    {
        var tenantId = RequireTenantId();
        var hasPendingRequest = await _db.ChangeApprovalRequests.AnyAsync(request =>
            request.TenantId == tenantId
            && request.EntityType == entityType
            && request.EntityId == entityId
            && request.Status == "Pending");
        if (hasPendingRequest)
            throw new ConflictException("A change request for this record is already awaiting approval.");

        var request = new ChangeApprovalRequest
        {
            TenantId = tenantId,
            EntityType = entityType,
            EntityId = entityId,
            EntityDisplayName = displayName,
            Action = action,
            CurrentDataJson = JsonSerializer.Serialize(currentData, JsonOptions),
            ProposedChangesJson = proposedChanges is null ? null : JsonSerializer.Serialize(proposedChanges, JsonOptions),
            RequestedByUserId = _tenantContext.CurrentUserId,
            RequestedByEmail = _tenantContext.CurrentUserEmail ?? string.Empty,
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.ChangeApprovalRequests.Add(request);
        await _db.SaveChangesAsync();
        await _auditService.LogTenantActivityAsync(
            $"Request{action}{entityType}", entityType, entityId.ToString(),
            new { requestId = request.Id, request.Status });

        var approvalTarget = _tenantContext.CurrentTenantRole is TenantRole.ItExecutive or TenantRole.ItSupport
            ? "IT Manager"
            : "Platform Admin";
        return new ChangeRequestReceiptDto(
            request.Id, request.Status, $"{entityType} {action.ToLowerInvariant()} request sent to {approvalTarget} for approval.");
    }

    private async Task ApplyApprovedRequestAsync(ChangeApprovalRequest request)
    {
        switch (request.EntityType, request.Action)
        {
            case ("Asset", "Edit"):
            {
                var dto = JsonSerializer.Deserialize<UpdateAssetDto>(request.ProposedChangesJson!, JsonOptions)
                    ?? throw new ValidationException("The saved asset edit request is invalid.");
                await _assetService.UpdateAssetAsync(request.EntityId, dto);
                break;
            }
            case ("Asset", "Delete"):
                await _assetService.DeleteAssetAsync(request.EntityId);
                break;
            case ("Employee", "Edit"):
            {
                var dto = JsonSerializer.Deserialize<UpdateEmployeeDto>(request.ProposedChangesJson!, JsonOptions)
                    ?? throw new ValidationException("The saved employee edit request is invalid.");
                await _employeeService.UpdateEmployeeAsync(request.EntityId, dto);
                break;
            }
            case ("Employee", "Delete"):
                await _employeeService.DeleteEmployeeAsync(request.EntityId);
                break;
            default:
                throw new ValidationException("The requested change type is not supported.");
        }
    }

    private static ChangeApprovalRequestDto MapRequest(ChangeApprovalRequest request) =>
        new(
            request.Id,
            request.TenantId,
            request.Tenant.DisplayName,
            request.EntityType,
            request.EntityId,
            request.EntityDisplayName,
            request.Action,
            request.Status,
            request.RequestedByEmail,
            request.CreatedAtUtc,
            request.CurrentDataJson,
            request.ProposedChangesJson);

    private Guid RequireTenantId() =>
        _tenantContext.CurrentTenantId
        ?? throw new TenantIsolationException("Tenant context is required.");

    private void RequirePlatformAdmin()
    {
        if (!_tenantContext.IsPlatformAdmin)
            throw new TenantIsolationException("Platform Admin access is required.");
    }

    private Guid RequireTenantManager()
    {
        if (_tenantContext.IsPlatformAdmin ||
            _tenantContext.CurrentTenantRole is not (TenantRole.TenantAdmin or TenantRole.ItManager))
            throw new TenantIsolationException("IT Manager access is required.");

        return RequireTenantId();
    }
}
