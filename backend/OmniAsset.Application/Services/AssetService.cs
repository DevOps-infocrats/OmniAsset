using System.Text.RegularExpressions;
using System.Text;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface IAssetService
{
    Task<List<AssetDto>> GetAssetsAsync(string? search, string? assetType, AssetStatus? status, Guid? employeeId, int page, int pageSize);
    Task<int> GetAssetCountAsync(string? search, string? assetType, AssetStatus? status, Guid? employeeId);
    Task<AssetDto> GetAssetByIdAsync(Guid id);
    Task<AssetDto> CreateAssetAsync(CreateAssetDto dto);
    Task<AssetDto> UpdateAssetAsync(Guid id, UpdateAssetDto dto);
    Task<AssetDto> AssignAssetAsync(Guid assetId, AssignAssetDto dto);
    Task<AssetDto> ReturnAssetAsync(Guid assetId, ReturnAssetDto dto);
    Task<AssetWorkflowResultDto> ConfirmAssetAssignmentAsync(ConfirmAssetAssignmentRequest request);
    Task<AssetWorkflowResultDto> SubmitAssetReturnReportAsync(SubmitAssetReturnRequest request);
    Task<AssetWorkflowResultDto> RequestAssetReturnReportAsync(Guid assetId);
    Task<List<AssetAssignmentHistoryDto>> GetAssignmentHistoryAsync(Guid assetId);
    Task DeleteAssetAsync(Guid id);
    Task<AssetImportPreviewDto> PreviewAssetImportAsync(Stream csvStream);
    Task<AssetImportResultDto> ConfirmAssetImportAsync(Stream csvStream);
    Task<byte[]> ExportAssetsCsvAsync(string? search, AssetStatus? status);
}

public class AssetService : IAssetService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IAuditService _auditService;
    private readonly IAssetWorkflowNotifier _workflowNotifier;

    public AssetService(
        IAppDbContext db,
        ITenantContext tenantContext,
        IAuditService auditService,
        IAssetWorkflowNotifier workflowNotifier)
    {
        _db = db;
        _tenantContext = tenantContext;
        _auditService = auditService;
        _workflowNotifier = workflowNotifier;
    }

    private Guid RequireTenantId() =>
        _tenantContext.CurrentTenantId ?? throw new TenantIsolationException("Tenant context is required.");

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static string NormalizeToHostname(string assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId)) return string.Empty;
        // Replace slashes, underscores, spaces, dots with hyphens for Windows NetBIOS/DNS hostname compatibility
        var normalized = Regex.Replace(assetId.Trim(), @"[/\\_\s\.]+", "-");
        // Remove any invalid characters (keep alphanumeric and hyphen)
        normalized = Regex.Replace(normalized, @"[^A-Za-z0-9\-]", "");
        // Trim hyphens from edges and limit to 15 chars for NetBIOS standard if needed, or 32 for DNS
        normalized = normalized.Trim('-');
        return string.IsNullOrEmpty(normalized) ? "ASSET-NODE" : normalized.ToUpperInvariant();
    }

    public async Task<List<AssetDto>> GetAssetsAsync(string? search, string? assetType, AssetStatus? status, Guid? employeeId, int page, int pageSize)
    {
        var tenantId = RequireTenantId();
        var query = _db.Assets
            .Include(a => a.Employee)
            .Include(a => a.Project)
            .Include(a => a.Device)
            .Include(a => a.AssignmentHistories)
            .Where(a => a.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(a => a.AssetId.ToLower().Contains(s)
                                  || a.NormalizedHostname.ToLower().Contains(s)
                                  || a.Manufacturer.ToLower().Contains(s)
                                  || a.Model.ToLower().Contains(s)
                                  || a.SerialNumber.ToLower().Contains(s));
        }

        if (!string.IsNullOrWhiteSpace(assetType)) query = query.Where(a => a.AssetType == assetType);
        if (status.HasValue) query = query.Where(a => a.Status == status.Value);
        if (employeeId.HasValue) query = query.Where(a => a.EmployeeId == employeeId.Value);

        var list = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return list.Select(MapDto).ToList();
    }

    public async Task<int> GetAssetCountAsync(string? search, string? assetType, AssetStatus? status, Guid? employeeId)
    {
        var tenantId = RequireTenantId();
        var query = _db.Assets.Where(a => a.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(a => a.AssetId.ToLower().Contains(s)
                                  || a.NormalizedHostname.ToLower().Contains(s)
                                  || a.Manufacturer.ToLower().Contains(s)
                                  || a.Model.ToLower().Contains(s)
                                  || a.SerialNumber.ToLower().Contains(s));
        }

        if (!string.IsNullOrWhiteSpace(assetType)) query = query.Where(a => a.AssetType == assetType);
        if (status.HasValue) query = query.Where(a => a.Status == status.Value);
        if (employeeId.HasValue) query = query.Where(a => a.EmployeeId == employeeId.Value);

        return await query.CountAsync();
    }

    public async Task<AssetDto> GetAssetByIdAsync(Guid id)
    {
        var tenantId = RequireTenantId();
        var asset = await _db.Assets
            .Include(a => a.Employee)
            .Include(a => a.Project)
            .Include(a => a.Device)
            .Include(a => a.AssignmentHistories)
            .FirstOrDefaultAsync(a => a.Id == id && a.TenantId == tenantId);

        if (asset == null)
            throw new NotFoundException(nameof(Asset), id);

        return MapDto(asset);
    }

    public async Task<AssetDto> CreateAssetAsync(CreateAssetDto dto)
    {
        var tenantId = RequireTenantId();
        if (dto.EmployeeId.HasValue)
            throw new ValidationException("Assets must be assigned through the employee confirmation workflow.");
        if (dto.Status == AssetStatus.Assigned)
            throw new ValidationException("New assets cannot start as assigned. Use the employee confirmation workflow.");

        var exactAssetId = dto.AssetId.Trim();

        // Validate AssetId uniqueness within this tenant
        var exists = await _db.Assets.AnyAsync(a => a.TenantId == tenantId && a.AssetId.ToLower() == exactAssetId.ToLower());
        if (exists)
            throw new ConflictException($"Asset ID '{exactAssetId}' already exists in this tenant.");

        // Check Tenant regex rules
        var settings = await _db.TenantSettings.FirstOrDefaultAsync(ts => ts.TenantId == tenantId);
        if (settings != null && !string.IsNullOrWhiteSpace(settings.AssetIdRegexPattern))
        {
            if (!Regex.IsMatch(exactAssetId, settings.AssetIdRegexPattern))
                throw new ValidationException($"Asset ID '{exactAssetId}' does not conform to tenant format rules: {settings.AssetIdRegexPattern}");
        }

        var normalizedHostname = NormalizeToHostname(exactAssetId);

        var asset = new Asset
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AssetId = exactAssetId,
            NormalizedHostname = normalizedHostname,
            AssetType = dto.AssetType.Trim(),
            Manufacturer = dto.Manufacturer.Trim(),
            Model = dto.Model.Trim(),
            SerialNumber = dto.SerialNumber.Trim(),
            ProjectId = dto.ProjectId,
            Condition = dto.Condition,
            Status = dto.EmployeeId.HasValue ? AssetStatus.Assigned : dto.Status,
            PurchaseDate = dto.PurchaseDate,
            WarrantyExpiry = dto.WarrantyExpiry,
            Remarks = dto.Remarks,
            AssetSubType = dto.AssetSubType,
            ConfigurationSpecification = dto.ConfigurationSpecification,
            Location = dto.Location,
            RackPosition = dto.RackPosition,
            MACAddress = dto.MACAddress,
            IPAddress = dto.IPAddress,
            FirmwareVersion = dto.FirmwareVersion,
            SoftwareVersion = dto.SoftwareVersion,
            Capacity = dto.Capacity,
            PowerRating = dto.PowerRating,
            PartNumber = dto.PartNumber,
            Vendor = dto.Vendor,
            PurchaseOrderNumber = dto.PurchaseOrderNumber,
            PurchaseCost = dto.PurchaseCost,
            Currency = dto.Currency,
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.Assets.Add(asset);

        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync("CreateAsset", nameof(Asset), asset.Id.ToString(), null, new { asset.AssetId, asset.NormalizedHostname });

        return await GetAssetByIdAsync(asset.Id);
    }

    public async Task<AssetDto> UpdateAssetAsync(Guid id, UpdateAssetDto dto)
    {
        var tenantId = RequireTenantId();
        var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == id && a.TenantId == tenantId);
        if (asset == null)
            throw new NotFoundException(nameof(Asset), id);

        if (asset.EmployeeId.HasValue && dto.Status != AssetStatus.Assigned)
            throw new ConflictException("An assigned asset must complete the return confirmation workflow before its status can change.");
        if (!asset.EmployeeId.HasValue && dto.Status == AssetStatus.Assigned)
            throw new ValidationException("Assets cannot be marked assigned without employee confirmation.");

        asset.AssetType = dto.AssetType.Trim();
        asset.Manufacturer = dto.Manufacturer.Trim();
        asset.Model = dto.Model.Trim();
        asset.SerialNumber = dto.SerialNumber.Trim();
        asset.Condition = dto.Condition;
        asset.Status = dto.Status;
        asset.PurchaseDate = dto.PurchaseDate;
        asset.WarrantyExpiry = dto.WarrantyExpiry;
        asset.Remarks = dto.Remarks;
        asset.AssetSubType = dto.AssetSubType;
        asset.ConfigurationSpecification = dto.ConfigurationSpecification;
        asset.Location = dto.Location;
        asset.RackPosition = dto.RackPosition;
        asset.MACAddress = dto.MACAddress;
        asset.IPAddress = dto.IPAddress;
        asset.FirmwareVersion = dto.FirmwareVersion;
        asset.SoftwareVersion = dto.SoftwareVersion;
        asset.Capacity = dto.Capacity;
        asset.PowerRating = dto.PowerRating;
        asset.PartNumber = dto.PartNumber;
        asset.Vendor = dto.Vendor;
        asset.PurchaseOrderNumber = dto.PurchaseOrderNumber;
        asset.PurchaseCost = dto.PurchaseCost;
        asset.Currency = dto.Currency;
        asset.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync("UpdateAsset", nameof(Asset), asset.Id.ToString(), null, new { asset.AssetId, asset.Status });

        return await GetAssetByIdAsync(asset.Id);
    }

    public async Task<AssetDto> AssignAssetAsync(Guid assetId, AssignAssetDto dto)
    {
        var tenantId = RequireTenantId();
        var asset = await _db.Assets
            .Include(a => a.AssignmentHistories)
            .FirstOrDefaultAsync(a => a.Id == assetId && a.TenantId == tenantId);
        if (asset == null)
            throw new NotFoundException(nameof(Asset), assetId);

        var employee = await _db.Employees.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == dto.EmployeeId);
        if (employee == null || employee.TenantId != tenantId)
            throw new TenantIsolationException("Employee does not exist in the current tenant.");
        if (employee.Status != EmploymentStatus.Active)
            throw new ConflictException("Cannot assign an asset to an inactive employee.");
        if (string.IsNullOrWhiteSpace(employee.OfficialEmail))
            throw new ValidationException("Employee must have an official email address to confirm an asset assignment.");
        if (asset.EmployeeId.HasValue || asset.Status != AssetStatus.InStock)
            throw new ConflictException("Only an in-stock asset can be assigned.");
        var pendingHistory = asset.AssignmentHistories
            .Where(h =>
                h.ReturnedAtUtc == null &&
                h.AssignmentConfirmationTokenHash != null &&
                h.AssignmentConfirmationExpiresAtUtc > DateTime.UtcNow &&
                h.AssignmentAcceptedAtUtc == null &&
                h.AssignmentDeclinedAtUtc == null)
            .OrderByDescending(h => h.AssignedAtUtc)
            .FirstOrDefault();

        if (pendingHistory != null && pendingHistory.EmployeeId != dto.EmployeeId)
            throw new ConflictException("This asset already has a pending assignment confirmation for another employee.");

        var isNewHistory = pendingHistory == null;
        var history = pendingHistory ?? new AssetAssignmentHistory
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AssetId = asset.Id,
            EmployeeId = dto.EmployeeId,
            AssignedAtUtc = DateTime.UtcNow,
            AssignedByUserId = _tenantContext.CurrentUserId,
            Remarks = dto.Remarks ?? "Assignment awaiting employee confirmation"
        };

        var token = GenerateWorkflowToken();
        var previousTokenHash = history.AssignmentConfirmationTokenHash;
        var previousTokenExpiration = history.AssignmentConfirmationExpiresAtUtc;
        history.AssignmentConfirmationTokenHash = HashWorkflowToken(token);
        history.AssignmentConfirmationExpiresAtUtc = DateTime.UtcNow.AddDays(7);
        if (isNewHistory)
            _db.AssetAssignmentHistories.Add(history);

        await _db.SaveChangesAsync();
        try
        {
            await _workflowNotifier.SendAssignmentConfirmationAsync(
                employee.OfficialEmail,
                employee.FullName,
                asset.AssetId,
                $"{asset.Manufacturer} {asset.Model} ({asset.AssetType})",
                token);
        }
        catch (EmailDeliveryException)
        {
            if (isNewHistory)
            {
                _db.AssetAssignmentHistories.Remove(history);
            }
            else
            {
                history.AssignmentConfirmationTokenHash = previousTokenHash;
                history.AssignmentConfirmationExpiresAtUtc = previousTokenExpiration;
            }

            await _db.SaveChangesAsync();
            throw;
        }

        await _auditService.LogTenantActivityAsync(
            "RequestAssetAssignmentConfirmation",
            nameof(Asset),
            asset.Id.ToString(),
            null,
            new { asset.AssetId, employee.EmployeeCode, employee.FullName });

        return await GetAssetByIdAsync(asset.Id);
    }

    public async Task<AssetDto> ReturnAssetAsync(Guid assetId, ReturnAssetDto dto)
    {
        var tenantId = RequireTenantId();
        var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == assetId && a.TenantId == tenantId);
        if (asset == null)
            throw new NotFoundException(nameof(Asset), assetId);

        if (!asset.EmployeeId.HasValue)
            throw new ConflictException("Asset is not currently assigned to any employee.");

        var openHistory = await _db.AssetAssignmentHistories
            .Where(h => h.AssetId == assetId && h.TenantId == tenantId &&
                        h.ReturnedAtUtc == null && h.AssignmentAcceptedAtUtc != null &&
                        h.AssignmentDeclinedAtUtc == null)
            .OrderByDescending(h => h.AssignedAtUtc)
            .FirstOrDefaultAsync();

        if (openHistory != null)
        {
            if (!openHistory.ReturnReportedAtUtc.HasValue || !openHistory.ReturnCondition.HasValue)
                throw new ConflictException("The employee has not submitted a return condition report yet.");

            openHistory.ReturnedAtUtc = DateTime.UtcNow;
            openHistory.ReturnedByUserId = _tenantContext.CurrentUserId;
            asset.Condition = openHistory.ReturnCondition.Value;
            openHistory.Remarks = string.IsNullOrWhiteSpace(dto.Remarks)
                ? openHistory.ReturnRemarks
                : $"{openHistory.ReturnRemarks}\nIT inspection: {dto.Remarks}".Trim();
        }
        else
        {
            throw new ConflictException("No active assignment record was found for this asset.");
        }

        var prevEmployeeId = asset.EmployeeId;
        var employee = await _db.Employees.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == prevEmployeeId && e.TenantId == tenantId);
        asset.EmployeeId = null;
        asset.Status = AssetStatus.InStock;
        asset.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync(
            "ConfirmAssetReturn",
            nameof(Asset),
            asset.Id.ToString(),
            new { prevEmployeeId },
            new { status = AssetStatus.InStock, condition = asset.Condition });

        if (employee != null)
            await _workflowNotifier.SendReturnCompletedAsync(
                employee.OfficialEmail,
                employee.FullName,
                asset.AssetId,
                openHistory.ReturnCondition.Value.ToString(),
                openHistory.ReturnRemarks);

        return await GetAssetByIdAsync(asset.Id);
    }

    public async Task<AssetWorkflowResultDto> ConfirmAssetAssignmentAsync(ConfirmAssetAssignmentRequest request)
    {
        var history = await FindWorkflowHistoryAsync(request.Token, assignment: true);
        _tenantContext.SetTenant(history.TenantId);
        if (history.AssignmentAcceptedAtUtc.HasValue || history.AssignmentDeclinedAtUtc.HasValue)
            throw new ConflictException("This assignment has already been confirmed or declined.");
        if (history.AssignmentConfirmationExpiresAtUtc <= DateTime.UtcNow)
            throw new ConflictException("This assignment confirmation link has expired. Ask your IT administrator to resend it.");

        history.AssignmentConfirmationTokenHash = null;
        history.AssignmentConfirmationExpiresAtUtc = null;
        if (!request.Accepted)
        {
            history.AssignmentDeclinedAtUtc = DateTime.UtcNow;
            history.Remarks = $"{history.Remarks}\nDeclined by employee.".Trim();
            await _db.SaveChangesAsync();
            return new AssetWorkflowResultDto("Assignment declined. The asset remains in stock.");
        }

        history.AssignmentAcceptedAtUtc = DateTime.UtcNow;
        history.Asset.EmployeeId = history.EmployeeId;
        history.Asset.Status = AssetStatus.Assigned;
        history.Asset.UpdatedAtUtc = DateTime.UtcNow;

        var returnToken = GenerateWorkflowToken();
        history.ReturnTokenHash = HashWorkflowToken(returnToken);
        await _db.SaveChangesAsync();

        try
        {
            await _workflowNotifier.SendReturnFormAsync(
                history.Employee.OfficialEmail,
                history.Employee.FullName,
                history.Asset.AssetId,
                $"{history.Asset.Manufacturer} {history.Asset.Model} ({history.Asset.AssetType})",
                returnToken);
        }
        catch (EmailDeliveryException)
        {
            history.AssignmentAcceptedAtUtc = null;
            history.AssignmentConfirmationTokenHash = HashWorkflowToken(request.Token);
            history.AssignmentConfirmationExpiresAtUtc = DateTime.UtcNow.AddDays(1);
            history.ReturnTokenHash = null;
            history.Asset.EmployeeId = null;
            history.Asset.Status = AssetStatus.InStock;
            await _db.SaveChangesAsync();
            throw;
        }

        await _auditService.LogTenantActivityAsync(
            "AcceptAssetAssignment",
            nameof(Asset),
            history.Asset.Id.ToString(),
            null,
            new { history.Asset.AssetId, Employee = history.Employee.FullName });

        return new AssetWorkflowResultDto("Assignment accepted. A separate return-report link has been emailed to you.");
    }

    public async Task<AssetWorkflowResultDto> SubmitAssetReturnReportAsync(SubmitAssetReturnRequest request)
    {
        if (!Enum.IsDefined(typeof(AssetCondition), request.Condition))
            throw new ValidationException("Select a valid asset condition.");

        var history = await FindWorkflowHistoryAsync(request.Token, assignment: false);
        _tenantContext.SetTenant(history.TenantId);
        if (!history.AssignmentAcceptedAtUtc.HasValue || history.ReturnedAtUtc.HasValue)
            throw new ConflictException("This asset is not awaiting a return report.");
        if (history.ReturnReportedAtUtc.HasValue)
            throw new ConflictException("A return report has already been submitted for this asset.");

        history.ReturnReportedAtUtc = DateTime.UtcNow;
        history.ReturnCondition = request.Condition;
        history.ReturnRemarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();
        history.ReturnTokenHash = null;
        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync(
            "SubmitAssetReturnReport",
            nameof(Asset),
            history.Asset.Id.ToString(),
            null,
            new { history.Asset.AssetId, Condition = request.Condition, history.ReturnRemarks });

        await _workflowNotifier.SendReturnReportReceivedAsync(
            history.Employee.OfficialEmail,
            history.Employee.FullName,
            history.Asset.AssetId,
            request.Condition.ToString(),
            history.ReturnRemarks);

        if (history.AssignedByUserId.HasValue)
        {
            var administrator = await _db.Users.FirstOrDefaultAsync(u =>
                u.Id == history.AssignedByUserId.Value && u.IsActive);
            if (administrator != null)
                await _workflowNotifier.SendReturnReportedToAdministratorAsync(
                    administrator.Email,
                    history.Employee.FullName,
                    history.Asset.AssetId,
                    request.Condition.ToString(),
                    history.ReturnRemarks);
        }

        return new AssetWorkflowResultDto("Return condition submitted. IT will inspect and confirm the return.");
    }

    public async Task<AssetWorkflowResultDto> RequestAssetReturnReportAsync(Guid assetId)
    {
        var tenantId = RequireTenantId();
        var asset = await _db.Assets
            .Include(a => a.Employee)
            .Include(a => a.AssignmentHistories)
            .FirstOrDefaultAsync(a => a.Id == assetId && a.TenantId == tenantId);
        if (asset == null)
            throw new NotFoundException(nameof(Asset), assetId);
        if (!asset.EmployeeId.HasValue || asset.Employee == null)
            throw new ConflictException("Only an assigned asset can have a return report requested.");
        if (string.IsNullOrWhiteSpace(asset.Employee.OfficialEmail))
            throw new ValidationException("The assigned employee does not have an official email address.");

        var history = asset.AssignmentHistories
            .Where(h => h.EmployeeId == asset.EmployeeId.Value && h.ReturnedAtUtc == null &&
                        h.AssignmentDeclinedAtUtc == null)
            .OrderByDescending(h => h.AssignedAtUtc)
            .FirstOrDefault();

        if (history == null)
        {
            history = new AssetAssignmentHistory
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                AssetId = asset.Id,
                EmployeeId = asset.EmployeeId.Value,
                AssignedAtUtc = DateTime.UtcNow,
                AssignedByUserId = _tenantContext.CurrentUserId,
                AssignmentAcceptedAtUtc = DateTime.UtcNow,
                Remarks = "Return-report link requested for an existing assignment."
            };
            _db.AssetAssignmentHistories.Add(history);
        }

        if (history.ReturnReportedAtUtc.HasValue)
            throw new ConflictException("The employee has already submitted a return report for this asset.");

        var token = GenerateWorkflowToken();
        history.ReturnTokenHash = HashWorkflowToken(token);
        await _db.SaveChangesAsync();

        try
        {
            await _workflowNotifier.SendReturnFormAsync(
                asset.Employee.OfficialEmail,
                asset.Employee.FullName,
                asset.AssetId,
                $"{asset.Manufacturer} {asset.Model} ({asset.AssetType})",
                token);
        }
        catch (EmailDeliveryException)
        {
            history.ReturnTokenHash = null;
            await _db.SaveChangesAsync();
            throw;
        }

        await _auditService.LogTenantActivityAsync(
            "RequestAssetReturnReport",
            nameof(Asset),
            asset.Id.ToString(),
            null,
            new { asset.AssetId, Employee = asset.Employee.FullName });

        return new AssetWorkflowResultDto($"Return report link sent to {asset.Employee.OfficialEmail}.");
    }

    private async Task<AssetAssignmentHistory> FindWorkflowHistoryAsync(string token, bool assignment)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new UnauthorizedException("Confirmation token is required.");

        var tokenHash = HashWorkflowToken(token);
        var history = await _db.AssetAssignmentHistories
            .IgnoreQueryFilters()
            .Include(h => h.Asset)
            .Include(h => h.Employee)
            .FirstOrDefaultAsync(h => assignment
                ? h.AssignmentConfirmationTokenHash == tokenHash
                : h.ReturnTokenHash == tokenHash);

        return history ?? throw new UnauthorizedException("This confirmation link is invalid or has already been used.");
    }

    private static string GenerateWorkflowToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static string HashWorkflowToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public async Task<List<AssetAssignmentHistoryDto>> GetAssignmentHistoryAsync(Guid assetId)
    {
        var tenantId = RequireTenantId();
        var histories = await _db.AssetAssignmentHistories
            .Include(h => h.Asset)
            .Include(h => h.Employee)
            .Where(h => h.AssetId == assetId && h.TenantId == tenantId)
            .OrderByDescending(h => h.AssignedAtUtc)
            .ToListAsync();

        return histories.Select(h => new AssetAssignmentHistoryDto(
            h.Id,
            h.AssetId,
            h.Asset.AssetId,
            h.EmployeeId,
            h.Employee.FullName,
            h.Employee.EmployeeCode,
            h.AssignedAtUtc,
            h.ReturnedAtUtc,
            h.AssignedByUserId?.ToString(),
            h.ReturnedByUserId?.ToString(),
            h.Remarks,
            h.AssignmentAcceptedAtUtc,
            h.AssignmentDeclinedAtUtc,
            h.ReturnReportedAtUtc,
            h.ReturnCondition,
            h.ReturnRemarks
        )).ToList();
    }

    public async Task DeleteAssetAsync(Guid id)
    {
        var tenantId = RequireTenantId();
        var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == id && a.TenantId == tenantId);
        if (asset == null)
            throw new NotFoundException(nameof(Asset), id);

        if (asset.Status == AssetStatus.Assigned)
            throw new ConflictException("Cannot delete an actively assigned asset. Please return it to stock first.");

        asset.IsDeleted = true;
        asset.DeletedAtUtc = DateTime.UtcNow;
        asset.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync("SoftDeleteAsset", nameof(Asset), asset.Id.ToString());
    }

    public async Task<AssetImportPreviewDto> PreviewAssetImportAsync(Stream csvStream)
    {
        return await BuildAssetImportPreviewAsync(csvStream);
    }

    private async Task<AssetImportPreviewDto> BuildAssetImportPreviewAsync(Stream csvStream)
    {
        var tenantId = RequireTenantId();

        using var reader = new StreamReader(
            csvStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);

        var csvContent = await reader.ReadToEndAsync();

        if (string.IsNullOrWhiteSpace(csvContent))
            throw new ValidationException("CSV file is empty.");

        var parsedRows = AssetCsvParser.Parse(csvContent);

        if (parsedRows.Count < 2)
            throw new ValidationException("CSV must contain a header and at least one asset row.");

        if (parsedRows.Count > 5001)
            throw new ValidationException("Maximum 5000 asset rows are allowed per import.");

        string[] expectedHeaders =
        {
            "AssetId", "AssetType", "AssetSubType", "Manufacturer", "Model", "SerialNumber",
            "ConfigurationSpecification", "Location", "RackPosition", "MACAddress", "IPAddress",
            "FirmwareVersion", "SoftwareVersion", "Capacity", "PowerRating", "PartNumber",
            "Vendor", "PurchaseOrderNumber", "PurchaseCost", "Currency", "Condition", "Status",
            "PurchaseDate", "WarrantyExpiry", "Remarks"
        };

        var headers = parsedRows[0]
            .Select(h => h.Trim().TrimStart('\uFEFF'))
            .ToArray();

        if (headers.Length != expectedHeaders.Length ||
            !headers.SequenceEqual(expectedHeaders, StringComparer.OrdinalIgnoreCase))
        {
            throw new ValidationException(
                "Invalid CSV headers. Download and use the official asset import template.");
        }

        var existingAssets = await _db.Assets
            .Where(a => a.TenantId == tenantId)
            .Select(a => new { a.AssetId, a.SerialNumber })
            .ToListAsync();

        var knownAssetIds = new HashSet<string>(
            existingAssets.Select(a => a.AssetId.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var knownSerials = new HashSet<string>(
            existingAssets.Select(a => a.SerialNumber.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var previewRows = new List<AssetImportPreviewRowDto>();
        var rowAssetIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rowSerials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var settings = await _db.TenantSettings
            .FirstOrDefaultAsync(ts => ts.TenantId == tenantId);

        for (var i = 1; i < parsedRows.Count; i++)
        {
            var cells = parsedRows[i];
            var errors = new List<string>();

            string Cell(int index) =>
                index < cells.Count ? cells[index].Trim() : string.Empty;

            var assetId = Cell(0);
            var assetType = Cell(1);
            var assetSubType = Cell(2);
            var manufacturer = Cell(3);
            var model = Cell(4);
            var serialNumber = Cell(5);
            var configurationSpecification = Cell(6);
            var location = Cell(7);
            var rackPosition = Cell(8);
            var macAddress = Cell(9);
            var ipAddress = Cell(10);
            var firmwareVersion = Cell(11);
            var softwareVersion = Cell(12);
            var capacity = Cell(13);
            var powerRating = Cell(14);
            var partNumber = Cell(15);
            var vendor = Cell(16);
            var purchaseOrderNumber = Cell(17);
            var purchaseCostText = Cell(18);
            var currency = Cell(19);
            var conditionText = Cell(20);
            var statusText = Cell(21);
            var purchaseDateText = Cell(22);
            var warrantyText = Cell(23);
            var remarks = Cell(24);

            if (cells.Count != expectedHeaders.Length)
                errors.Add($"Row must contain exactly {expectedHeaders.Length} columns.");

            if (string.IsNullOrWhiteSpace(assetId))
                errors.Add("AssetId is required.");
            else
            {
                if (knownAssetIds.Contains(assetId) || !rowAssetIds.Add(assetId))
                    errors.Add($"Duplicate AssetId: {assetId}");

                if (settings != null &&
                    !string.IsNullOrWhiteSpace(settings.AssetIdRegexPattern))
                {
                    try
                    {
                        if (!Regex.IsMatch(assetId, settings.AssetIdRegexPattern))
                            errors.Add("AssetId does not match tenant format rules.");
                    }
                    catch (ArgumentException)
                    {
                        errors.Add("Tenant AssetId format rule is invalid. Contact administrator.");
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(assetType))
                errors.Add("AssetType is required.");

            if (string.IsNullOrWhiteSpace(manufacturer))
                errors.Add("Manufacturer is required.");

            if (string.IsNullOrWhiteSpace(model))
                errors.Add("Model is required.");

            if (!string.IsNullOrWhiteSpace(serialNumber) &&
                (knownSerials.Contains(serialNumber) || !rowSerials.Add(serialNumber)))
                errors.Add($"Duplicate SerialNumber: {serialNumber}");

            if (!string.IsNullOrWhiteSpace(purchaseCostText) &&
                (!decimal.TryParse(purchaseCostText, NumberStyles.Number, CultureInfo.InvariantCulture, out var purchaseCost) ||
                 purchaseCost < 0))
                errors.Add("PurchaseCost must be a non-negative decimal number.");

            if (!Enum.TryParse<AssetCondition>(conditionText, true, out var condition) ||
                !Enum.IsDefined(typeof(AssetCondition), condition))
                errors.Add("Condition must be New, Good, Fair, Poor or Damaged.");

            if (!Enum.TryParse<AssetStatus>(statusText, true, out var status) ||
                !Enum.IsDefined(typeof(AssetStatus), status))
            {
                errors.Add("Invalid Status.");
            }
            else if (status == AssetStatus.Assigned)
            {
                errors.Add("Assigned status is not supported in bulk import. Assign the asset separately.");
            }

            if (!string.IsNullOrWhiteSpace(purchaseDateText) &&
                !DateTime.TryParseExact(
                    purchaseDateText, "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                errors.Add("PurchaseDate must use yyyy-MM-dd format.");

            if (!string.IsNullOrWhiteSpace(warrantyText) &&
                !DateTime.TryParseExact(
                    warrantyText, "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                errors.Add("WarrantyExpiry must use yyyy-MM-dd format.");

            previewRows.Add(new AssetImportPreviewRowDto(
                i + 1,
                assetId,
                assetType,
                manufacturer,
                model,
                serialNumber,
                NullIfBlank(assetSubType),
                NullIfBlank(configurationSpecification),
                NullIfBlank(location),
                NullIfBlank(rackPosition),
                NullIfBlank(macAddress),
                NullIfBlank(ipAddress),
                NullIfBlank(firmwareVersion),
                NullIfBlank(softwareVersion),
                NullIfBlank(capacity),
                NullIfBlank(powerRating),
                NullIfBlank(partNumber),
                NullIfBlank(vendor),
                NullIfBlank(purchaseOrderNumber),
                NullIfBlank(purchaseCostText),
                NullIfBlank(currency),
                conditionText,
                statusText,
                purchaseDateText,
                warrantyText,
                remarks,
                errors.Count == 0,
                errors
            ));
        }

        return new AssetImportPreviewDto(
            previewRows.Count,
            previewRows.Count(r => r.IsValid),
            previewRows.Count(r => !r.IsValid),
            previewRows
        );
    }

    public async Task<AssetImportResultDto> ConfirmAssetImportAsync(Stream csvStream)
    {
        var tenantId = RequireTenantId();
        var preview = await BuildAssetImportPreviewAsync(csvStream);

        if (preview.InvalidRows > 0)
            throw new ValidationException(
                $"Import rejected. {preview.InvalidRows} row(s) contain validation errors. Correct the CSV and preview it again.");

        var assets = preview.Rows.Select(row => new Asset
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AssetId = row.AssetId,
            NormalizedHostname = NormalizeToHostname(row.AssetId),
            AssetType = row.AssetType,
            Manufacturer = row.Manufacturer,
            Model = row.Model,
            SerialNumber = row.SerialNumber,
            AssetSubType = row.AssetSubType,
            ConfigurationSpecification = row.ConfigurationSpecification,
            Location = row.Location,
            RackPosition = row.RackPosition,
            MACAddress = row.MACAddress,
            IPAddress = row.IPAddress,
            FirmwareVersion = row.FirmwareVersion,
            SoftwareVersion = row.SoftwareVersion,
            Capacity = row.Capacity,
            PowerRating = row.PowerRating,
            PartNumber = row.PartNumber,
            Vendor = row.Vendor,
            PurchaseOrderNumber = row.PurchaseOrderNumber,
            PurchaseCost = string.IsNullOrWhiteSpace(row.PurchaseCost)
                ? null
                : decimal.Parse(row.PurchaseCost, NumberStyles.Number, CultureInfo.InvariantCulture),
            Currency = row.Currency,
            Condition = Enum.Parse<AssetCondition>(row.Condition, true),
            Status = Enum.Parse<AssetStatus>(row.Status, true),
            PurchaseDate = string.IsNullOrWhiteSpace(row.PurchaseDate)
                ? null
                : DateTime.ParseExact(row.PurchaseDate, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            WarrantyExpiry = string.IsNullOrWhiteSpace(row.WarrantyExpiry)
                ? null
                : DateTime.ParseExact(row.WarrantyExpiry, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Remarks = string.IsNullOrWhiteSpace(row.Remarks) ? null : row.Remarks,
            CreatedAtUtc = DateTime.UtcNow
        }).ToList();

        _db.Assets.AddRange(assets);
        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync(
            "BulkImportAssets",
            nameof(Asset),
            null,
            null,
            new { ImportedCount = assets.Count }
        );

        return new AssetImportResultDto(assets.Count);
    }

    public async Task<byte[]> ExportAssetsCsvAsync(string? search, AssetStatus? status)
    {
        var tenantId = RequireTenantId();

        var query = _db.Assets
            .AsNoTracking()
            .Where(a => a.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();

            query = query.Where(a =>
                a.AssetId.ToLower().Contains(term) ||
                a.NormalizedHostname.ToLower().Contains(term) ||
                a.Manufacturer.ToLower().Contains(term) ||
                a.Model.ToLower().Contains(term) ||
                a.SerialNumber.ToLower().Contains(term));
        }

        if (status.HasValue)
            query = query.Where(a => a.Status == status.Value);

        var assets = await query.OrderBy(a => a.AssetId).ToListAsync();

        static string CsvCell(string? value)
        {
            value ??= string.Empty;

            // Protect spreadsheet users from formula injection.
            var first = value.TrimStart();
            if (first.StartsWith("=") || first.StartsWith("+") ||
                first.StartsWith("-") || first.StartsWith("@") ||
                first.StartsWith("\t") || first.StartsWith("\r"))
            {
                value = "'" + value;
            }

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        var builder = new StringBuilder();
        builder.AppendLine(
            "AssetId,AssetType,AssetSubType,Manufacturer,Model,SerialNumber,ConfigurationSpecification,Location,RackPosition,MACAddress,IPAddress,FirmwareVersion,SoftwareVersion,Capacity,PowerRating,PartNumber,Vendor,PurchaseOrderNumber,PurchaseCost,Currency,Condition,Status,PurchaseDate,WarrantyExpiry,Remarks");

        foreach (var asset in assets)
        {
            var fields = new[]
            {
                asset.AssetId,
                asset.AssetType,
                asset.AssetSubType ?? "",
                asset.Manufacturer,
                asset.Model,
                asset.SerialNumber,
                asset.ConfigurationSpecification ?? "",
                asset.Location ?? "",
                asset.RackPosition ?? "",
                asset.MACAddress ?? "",
                asset.IPAddress ?? "",
                asset.FirmwareVersion ?? "",
                asset.SoftwareVersion ?? "",
                asset.Capacity ?? "",
                asset.PowerRating ?? "",
                asset.PartNumber ?? "",
                asset.Vendor ?? "",
                asset.PurchaseOrderNumber ?? "",
                asset.PurchaseCost?.ToString(CultureInfo.InvariantCulture) ?? "",
                asset.Currency ?? "",
                asset.Condition.ToString(),
                asset.Status.ToString(),
                asset.PurchaseDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                asset.WarrantyExpiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                asset.Remarks ?? ""
            };

            builder.AppendLine(string.Join(",", fields.Select(CsvCell)));
        }

        await _auditService.LogTenantActivityAsync(
            "ExportAssetsCsv",
            nameof(Asset),
            null,
            null,
            new { ExportedCount = assets.Count }
        );

        return new UTF8Encoding(true).GetBytes(builder.ToString());
    }
    private static AssetDto MapDto(Asset a)
    {
        var currentAssignment = a.AssignmentHistories
            .Where(h => h.ReturnedAtUtc == null)
            .OrderByDescending(h => h.AssignedAtUtc)
            .FirstOrDefault();

        return new AssetDto(
            a.Id, a.AssetId, a.NormalizedHostname, a.AssetType, a.Manufacturer, a.Model,
            a.SerialNumber, a.EmployeeId, a.Employee?.FullName, a.Employee?.EmployeeCode,
            a.ProjectId, a.Project?.Name, a.Condition, a.Status, a.PurchaseDate,
            a.WarrantyExpiry, a.Remarks, a.AssetSubType, a.ConfigurationSpecification,
            a.Location, a.RackPosition, a.MACAddress, a.IPAddress, a.FirmwareVersion,
            a.SoftwareVersion, a.Capacity, a.PowerRating, a.PartNumber, a.Vendor,
            a.PurchaseOrderNumber, a.PurchaseCost, a.Currency,
            a.DeviceId, a.Device?.Hostname, a.Device?.Status,
            currentAssignment?.AssignmentConfirmationTokenHash != null &&
                currentAssignment.AssignmentConfirmationExpiresAtUtc > DateTime.UtcNow,
            currentAssignment?.ReturnReportedAtUtc != null,
            currentAssignment?.ReturnCondition,
            currentAssignment?.ReturnRemarks,
            currentAssignment?.ReturnReportedAtUtc);
    }
}


