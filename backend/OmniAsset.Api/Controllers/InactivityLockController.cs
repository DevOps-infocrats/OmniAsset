using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/inactivity-lock")]
[Route("api/inactivity-lock")]
[Authorize(Policy = "TenantUser")]
public class InactivityLockController : ControllerBase
{
    private readonly IInactivityLockService _inactivityLockService;

    public InactivityLockController(IInactivityLockService inactivityLockService)
    {
        _inactivityLockService = inactivityLockService;
    }

    [HttpGet("policy")]
    [ProducesResponseType(typeof(InactivityLockPolicyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTenantPolicy(CancellationToken ct)
    {
        return Ok(await _inactivityLockService.GetTenantPolicyAsync(ct));
    }

    [HttpPut("policy")]
    [ProducesResponseType(typeof(InactivityLockPolicyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTenantPolicy([FromBody] UpdateInactivityLockPolicyRequest request, CancellationToken ct)
    {
        return Ok(await _inactivityLockService.UpsertTenantPolicyAsync(request, ct));
    }

    [HttpPut("devices/{deviceId:guid}/override")]
    [ProducesResponseType(typeof(InactivityLockPolicyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> SetDeviceOverride(Guid deviceId, [FromBody] UpdateInactivityLockPolicyRequest request, CancellationToken ct)
    {
        return Ok(await _inactivityLockService.SetDeviceOverrideAsync(deviceId, request, ct));
    }

    [HttpDelete("devices/{deviceId:guid}/override")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ClearDeviceOverride(Guid deviceId, CancellationToken ct)
    {
        await _inactivityLockService.ClearDeviceOverrideAsync(deviceId, ct);
        return NoContent();
    }

    [HttpGet("devices")]
    [ProducesResponseType(typeof(List<InactivityLockDeviceDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMonitoredDevices(
        [FromQuery] string? search,
        [FromQuery] InactivityLockStatus? status,
        CancellationToken ct)
    {
        return Ok(await _inactivityLockService.GetMonitoredDevicesAsync(search, status, ct));
    }

    [HttpPost("devices/{deviceId:guid}/generate-key")]
    [ProducesResponseType(typeof(GeneratedUnlockKeyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GenerateUnlockKey(Guid deviceId, CancellationToken ct)
    {
        return Ok(await _inactivityLockService.GenerateUnlockKeyAsync(deviceId, ct));
    }

    [HttpGet("history")]
    [ProducesResponseType(typeof(List<DeviceUnlockKeyLogDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory([FromQuery] Guid? deviceId, CancellationToken ct)
    {
        return Ok(await _inactivityLockService.GetUnlockKeyHistoryAsync(deviceId, ct));
    }
}
