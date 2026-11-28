using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/platform/change-requests")]
[Authorize(Policy = "PlatformAdminOnly")]
public class PlatformChangeRequestsController : ControllerBase
{
    private readonly IChangeApprovalService _changeApprovalService;

    public PlatformChangeRequestsController(IChangeApprovalService changeApprovalService)
    {
        _changeApprovalService = changeApprovalService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(List<ChangeApprovalRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPendingRequests()
    {
        return Ok(await _changeApprovalService.GetPendingRequestsAsync());
    }

    [HttpPost("{id:guid}/review")]
    [ProducesResponseType(typeof(ChangeApprovalRequestDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ReviewRequest(Guid id, [FromBody] ReviewChangeRequestDto decision)
    {
        return Ok(await _changeApprovalService.ReviewRequestAsync(id, decision));
    }

    [HttpGet("deleted")]
    [ProducesResponseType(typeof(List<DeletedRecordDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeletedRecords()
    {
        return Ok(await _changeApprovalService.GetDeletedRecordsAsync());
    }

    [HttpPost("deleted/{entityType}/{id:guid}/restore")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RestoreDeletedRecord(string entityType, Guid id)
    {
        await _changeApprovalService.RestoreDeletedRecordAsync(entityType, id);
        return NoContent();
    }
}
