using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/tenant/team")]
[Authorize(Policy = "TenantUser")]
public sealed class TenantTeamController : ControllerBase
{
    private readonly ITenantService _tenantService;

    public TenantTeamController(ITenantService tenantService)
    {
        _tenantService = tenantService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(List<TenantUserDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTeam()
    {
        return Ok(await _tenantService.GetCurrentTenantTeamAsync());
    }

    [HttpPost]
    [ProducesResponseType(typeof(TenantUserDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> AddTeamMember([FromBody] AddTenantTeamMemberRequest request)
    {
        return StatusCode(StatusCodes.Status201Created, await _tenantService.AddTenantTeamMemberAsync(request));
    }
}
