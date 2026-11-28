using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/devices")]
[Authorize]
public class DevicesController : ControllerBase
{
    private readonly IDeviceService _deviceService;

    public DevicesController(IDeviceService deviceService)
    {
        _deviceService = deviceService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(List<DeviceDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDevices(
        [FromQuery] string? search,
        [FromQuery] DeviceStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        var list = await _deviceService.GetDevicesAsync(search, status, page, pageSize);
        var total = await _deviceService.GetDeviceCountAsync(search, status);
        return Ok(new { data = list, total, page, pageSize });
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(DeviceDetailDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeviceById(Guid id)
    {
        var result = await _deviceService.GetDeviceByIdAsync(id);
        return Ok(result);
    }

    [HttpPost("{id:guid}/revoke")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RevokeDevice(Guid id, [FromBody] RevokeRequest req)
    {
        await _deviceService.RevokeDeviceAsync(id, req.Reason ?? "Administrative revocation");
        return NoContent();
    }

    [HttpPost("{id:guid}/reactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ReactivateDevice(Guid id)
    {
        await _deviceService.ReactivateDeviceAsync(id);
        return NoContent();
    }
}

public record RevokeRequest(string? Reason);

[ApiController]
[Route("api/v1/device-enrollment")]
[Authorize]
public class DeviceEnrollmentController : ControllerBase
{
    private readonly IEnrollmentService _enrollmentService;

    public DeviceEnrollmentController(IEnrollmentService enrollmentService)
    {
        _enrollmentService = enrollmentService;
    }

    [HttpGet("invitations")]
    [ProducesResponseType(typeof(List<EnrollmentInvitationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInvitations()
    {
        var result = await _enrollmentService.GetInvitationsAsync();
        return Ok(result);
    }

    [HttpPost("invitation")]
    [ProducesResponseType(typeof(EnrollmentInvitationDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateInvitation([FromBody] CreateEnrollmentInvitationRequest request)
    {
        var result = await _enrollmentService.CreateInvitationAsync(request);
        return Ok(result);
    }
}
