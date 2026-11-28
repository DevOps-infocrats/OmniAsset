using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/locations")]
[Authorize]
public class LocationsController : ControllerBase
{
    private readonly ILocationService _locationService;

    public LocationsController(ILocationService locationService)
    {
        _locationService = locationService;
    }

    [HttpGet("devices/{deviceId:guid}")]
    [ProducesResponseType(typeof(List<DeviceLocationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLocationHistory(Guid deviceId, [FromQuery] int limit = 50)
    {
        var result = await _locationService.GetDeviceLocationHistoryAsync(deviceId, limit);
        return Ok(result);
    }

    [HttpGet("latest")]
    [ProducesResponseType(typeof(List<DeviceLocationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLatestLocations()
    {
        var result = await _locationService.GetLatestTenantDeviceLocationsAsync();
        return Ok(result);
    }
}

[ApiController]
[Route("api/v1/dashboard")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboardService;

    public DashboardController(IDashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    [HttpGet("stats")]
    [ProducesResponseType(typeof(DashboardStatsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStats()
    {
        var result = await _dashboardService.GetTenantDashboardStatsAsync();
        return Ok(result);
    }

    [HttpGet("audit-logs")]
    [ProducesResponseType(typeof(List<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAuditLogs([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        var result = await _dashboardService.GetTenantAuditLogsAsync(page, pageSize);
        return Ok(result);
    }
}
