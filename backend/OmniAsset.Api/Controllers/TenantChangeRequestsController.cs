using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/tenant/change-requests")]
[Authorize(Policy = "TenantUser")]
public sealed class TenantChangeRequestsController : ControllerBase
{
    private readonly IChangeApprovalService _changeApprovalService;

    public TenantChangeRequestsController(IChangeApprovalService changeApprovalService)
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
}
