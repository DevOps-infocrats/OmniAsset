using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using OmniAsset.Api.Hubs;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/assets")]
[Authorize]
public class AssetsController : ControllerBase
{
    private readonly IAssetService _assetService;
    private readonly IChangeApprovalService _changeApprovalService;
    private readonly ITenantContext _tenantContext;
    private readonly IHubContext<DeviceHub> _hubContext;

    public AssetsController(
        IAssetService assetService,
        IChangeApprovalService changeApprovalService,
        ITenantContext tenantContext,
        IHubContext<DeviceHub> hubContext)
    {
        _assetService = assetService;
        _changeApprovalService = changeApprovalService;
        _tenantContext = tenantContext;
        _hubContext = hubContext;
    }

    [HttpGet]
    [ProducesResponseType(typeof(List<AssetDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAssets(
        [FromQuery] string? search,
        [FromQuery] string? assetType,
        [FromQuery] AssetStatus? status,
        [FromQuery] Guid? employeeId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        var list = await _assetService.GetAssetsAsync(search, assetType, status, employeeId, page, pageSize);
        var total = await _assetService.GetAssetCountAsync(search, assetType, status, employeeId);
        return Ok(new { data = list, total, page, pageSize });
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(AssetDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAssetById(Guid id)
    {
        var result = await _assetService.GetAssetByIdAsync(id);
        return Ok(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(AssetDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateAsset([FromBody] CreateAssetDto dto)
    {
        var result = await _assetService.CreateAssetAsync(dto);
        return CreatedAtAction(nameof(GetAssetById), new { id = result.Id }, result);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(AssetDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ChangeRequestReceiptDto), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> UpdateAsset(Guid id, [FromBody] UpdateAssetDto dto)
    {
        if (CanApplyAssetChangesDirectly())
            return Ok(await _assetService.UpdateAssetAsync(id, dto));

        var request = await _changeApprovalService.RequestAssetUpdateAsync(id, dto);
        return Accepted(request);
    }

    [HttpPost("{id:guid}/assign")]
    [ProducesResponseType(typeof(AssetDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> AssignAsset(Guid id, [FromBody] AssignAssetDto dto)
    {
        var result = await _assetService.AssignAssetAsync(id, dto);
        return Ok(result);
    }

    [HttpPost("{id:guid}/return")]
    [ProducesResponseType(typeof(AssetDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ReturnAsset(Guid id, [FromBody] ReturnAssetDto dto)
    {
        var result = await _assetService.ReturnAssetAsync(id, dto);
        return Ok(result);
    }

    [HttpPost("{id:guid}/return-report-request")]
    [ProducesResponseType(typeof(AssetWorkflowResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestReturnReport(Guid id)
    {
        var result = await _assetService.RequestAssetReturnReportAsync(id);
        return Ok(result);
    }

    [AllowAnonymous]
    [HttpPost("workflow/assignment-confirmation")]
    [ProducesResponseType(typeof(AssetWorkflowResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmAssignment([FromBody] ConfirmAssetAssignmentRequest request)
    {
        var result = await _assetService.ConfirmAssetAssignmentAsync(request);
        if (request.Accepted && _tenantContext.CurrentTenantId is Guid tenantId)
        {
            await _hubContext.Clients.Group($"Tenant_{tenantId}")
                .SendAsync("AssetAssignmentConfirmed", new { });
        }

        return Ok(result);
    }

    [AllowAnonymous]
    [HttpPost("workflow/return-report")]
    [ProducesResponseType(typeof(AssetWorkflowResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> SubmitReturnReport([FromBody] SubmitAssetReturnRequest request)
    {
        var result = await _assetService.SubmitAssetReturnReportAsync(request);
        return Ok(result);
    }

    [HttpGet("{id:guid}/history")]
    [ProducesResponseType(typeof(List<AssetAssignmentHistoryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAssetHistory(Guid id)
    {
        var result = await _assetService.GetAssignmentHistoryAsync(id);
        return Ok(result);
    }

    // Download CSV template
    [HttpGet("import/template")]
    [Produces("text/csv")]
    public IActionResult DownloadAssetImportTemplate()
    {
        const string csv =
            "AssetId,AssetType,AssetSubType,Manufacturer,Model,SerialNumber,ConfigurationSpecification,Location,RackPosition,MACAddress,IPAddress,FirmwareVersion,SoftwareVersion,Capacity,PowerRating,PartNumber,Vendor,PurchaseOrderNumber,PurchaseCost,Currency,Condition,Status,PurchaseDate,WarrantyExpiry,Remarks\r\n";

        var bytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(csv))
            .ToArray();

        return File(bytes, "text/csv; charset=utf-8", "asset-import-template.csv");
    }

    // Preview and validate CSV
    [HttpPost("import/preview")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> PreviewAssetImport(IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please select a non-empty CSV file." });

        await using var stream = file.OpenReadStream();
        var result = await _assetService.PreviewAssetImportAsync(stream);
        return Ok(result);
    }

    // Confirm import after revalidation
    [HttpPost("import/confirm")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> ConfirmAssetImport(IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please select a non-empty CSV file." });

        await using var stream = file.OpenReadStream();
        var result = await _assetService.ConfirmAssetImportAsync(stream);
        return Ok(result);
    }

    // Export all matching tenant assets
    [HttpGet("export")]
    [Produces("text/csv")]
    public async Task<IActionResult> ExportAssets(
        [FromQuery] string? search,
        [FromQuery] AssetStatus? status)
    {
        var csvBytes = await _assetService.ExportAssetsCsvAsync(search, status);

        return File(
            csvBytes,
            "text/csv; charset=utf-8",
            $"assets-export-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv");
    }

    private bool CanApplyAssetChangesDirectly() =>
        _tenantContext.IsPlatformAdmin ||
        _tenantContext.CurrentTenantRole is TenantRole.TenantAdmin or TenantRole.ItManager;

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ChangeRequestReceiptDto), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> DeleteAsset(Guid id)
    {
        if (CanApplyAssetChangesDirectly())
        {
            await _assetService.DeleteAssetAsync(id);
            return NoContent();
        }

        var request = await _changeApprovalService.RequestAssetDeleteAsync(id);
        return Accepted(request);
    }
}


