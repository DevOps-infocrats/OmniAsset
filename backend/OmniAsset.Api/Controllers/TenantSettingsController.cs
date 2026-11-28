using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/tenant")]
[Authorize]
public class TenantSettingsController : ControllerBase
{
    private readonly ITenantService _tenantService;
    private readonly ITenantContext _tenantContext;

    public TenantSettingsController(ITenantService tenantService, ITenantContext tenantContext)
    {
        _tenantService = tenantService;
        _tenantContext = tenantContext;
    }

    [HttpGet("settings")]
    [ProducesResponseType(typeof(TenantSettingsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSettings()
    {
        if (!_tenantContext.CurrentTenantId.HasValue) return Forbid();
        var result = await _tenantService.GetTenantSettingsAsync(_tenantContext.CurrentTenantId.Value);
        return Ok(result);
    }

    [HttpPut("settings")]
    [ProducesResponseType(typeof(TenantSettingsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateTenantSettingsRequest request)
    {
        if (!_tenantContext.CurrentTenantId.HasValue) return Forbid();
        var result = await _tenantService.UpdateTenantSettingsAsync(_tenantContext.CurrentTenantId.Value, request);
        return Ok(result);
    }
}
