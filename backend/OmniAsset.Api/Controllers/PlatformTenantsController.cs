using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/platform")]
[Authorize(Policy = "PlatformAdminOnly")]
public class PlatformTenantsController : ControllerBase
{
    private readonly ITenantService _tenantService;
    private readonly IDashboardService _dashboardService;

    public PlatformTenantsController(ITenantService tenantService, IDashboardService dashboardService)
    {
        _tenantService = tenantService;
        _dashboardService = dashboardService;
    }

    [HttpGet("tenants")]
    [ProducesResponseType(typeof(PagedResult<TenantDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTenants([FromQuery] TenantQueryParameters query)
    {
        var result = await _tenantService.GetTenantsPagedAsync(query);
        return Ok(result);
    }

    [HttpGet("tenants/all-summaries")]
    [ProducesResponseType(typeof(List<TenantSummaryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllTenantSummaries()
    {
        var result = await _tenantService.GetAllTenantsAsync();
        return Ok(result);
    }

    [HttpGet("tenants/{id:guid}")]
    [ProducesResponseType(typeof(TenantDetailDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTenantById(Guid id)
    {
        var result = await _tenantService.GetTenantByIdAsync(id);
        return Ok(result);
    }

    [HttpPost("tenants")]
    [ProducesResponseType(typeof(TenantDetailDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateTenant([FromBody] CreateTenantRequest request)
    {
        var result = await _tenantService.CreateTenantAsync(request);
        return CreatedAtAction(nameof(GetTenantById), new { id = result.Id }, result);
    }

    [HttpPut("tenants/{id:guid}")]
    [ProducesResponseType(typeof(TenantDetailDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTenant(Guid id, [FromBody] UpdateTenantRequest request)
    {
        var result = await _tenantService.UpdateTenantAsync(id, request);
        return Ok(result);
    }

    [HttpPut("tenants/{id:guid}/status")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetTenantStatus(Guid id, [FromBody] TenantStatus status)
    {
        await _tenantService.SetTenantStatusAsync(id, status);
        return NoContent();
    }

    [HttpPost("tenants/{id:guid}/admins")]
    [ProducesResponseType(typeof(TenantUserDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> AssignTenantAdmin(Guid id, [FromBody] AssignTenantAdminRequest request)
    {
        var result = await _tenantService.AssignTenantAdminAsync(id, request);
        return Ok(result);
    }

    [HttpGet("tenants/{id:guid}/users")]
    [ProducesResponseType(typeof(List<TenantUserDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTenantUsers(Guid id)
    {
        var result = await _tenantService.GetTenantUsersAsync(id);
        return Ok(result);
    }

    [HttpPut("tenants/{id:guid}/features")]
    [ProducesResponseType(typeof(FeatureSettingsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTenantFeatures(Guid id, [FromBody] FeatureSettingsDto request)
    {
        var result = await _tenantService.UpdateTenantFeaturesAsync(id, request);
        return Ok(result);
    }

    [HttpPost("tenants/seed-development-companies")]
    [ProducesResponseType(typeof(List<TenantDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SeedDevelopmentCompanies()
    {
        var result = await _tenantService.SeedDevelopmentCompaniesAsync();
        return Ok(result);
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetPlatformDashboard()
    {
        var result = await _dashboardService.GetPlatformDashboardStatsAsync();
        return Ok(result);
    }
}
