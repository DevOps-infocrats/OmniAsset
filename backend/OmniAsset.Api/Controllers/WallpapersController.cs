using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/wallpapers")]
[Route("api/wallpapers")]
[Authorize(Policy = "TenantUser")]
public class WallpapersController : ControllerBase
{
    private readonly IWallpaperModuleService _wallpaperService;

    public WallpapersController(IWallpaperModuleService wallpaperService)
    {
        _wallpaperService = wallpaperService;
    }

    // --- Wallpaper Templates ---

    [HttpGet("templates")]
    [ProducesResponseType(typeof(List<WallpaperTemplateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTemplates(CancellationToken ct)
    {
        var result = await _wallpaperService.GetWallpaperTemplatesAsync(ct);
        return Ok(result);
    }

    [HttpPost("templates")]
    [RequestSizeLimit(25 * 1024 * 1024)]
    [ProducesResponseType(typeof(WallpaperTemplateDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateTemplate(
        [FromForm] string name,
        [FromForm] string? description,
        [FromForm] WallpaperStyle wallpaperStyle,
        [FromForm] bool useDesktopImageForLockScreen,
        [FromForm] bool applyToAllDevices,
        [FromForm] DateTime? scheduledAtUtc,
        IFormFile desktopImage,
        IFormFile? lockScreenImage,
        CancellationToken ct)
    {
        if (desktopImage == null || desktopImage.Length == 0)
            return BadRequest(new { message = "Desktop image file is required." });

        await using var desktopStream = desktopImage.OpenReadStream();
        await using var lockStream = lockScreenImage?.OpenReadStream();

        var input = new CreateWallpaperTemplateInput(
            Name: name,
            Description: description,
            WallpaperStyle: wallpaperStyle,
            UseDesktopImageForLockScreen: useDesktopImageForLockScreen,
            ApplyToAllDevices: applyToAllDevices,
            ScheduledAtUtc: scheduledAtUtc,
            DesktopFileName: desktopImage.FileName,
            DesktopContentType: desktopImage.ContentType,
            DesktopStream: desktopStream,
            LockScreenFileName: lockScreenImage?.FileName,
            LockScreenContentType: lockScreenImage?.ContentType,
            LockScreenStream: lockStream
        );

        var created = await _wallpaperService.CreateWallpaperTemplateAsync(input, ct);
        return CreatedAtAction(nameof(GetTemplates), new { id = created.Id }, created);
    }

    [HttpGet("templates/{id:guid}/preview/{kind}")]
    public async Task<IActionResult> PreviewTemplate(Guid id, string kind, CancellationToken ct)
    {
        var (stream, contentType, fileName) = await _wallpaperService.OpenTemplatePreviewAsync(id, kind, ct);
        return File(stream, contentType, fileName);
    }

    [HttpPut("templates/{id:guid}")]
    [RequestSizeLimit(25 * 1024 * 1024)]
    [ProducesResponseType(typeof(WallpaperTemplateDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTemplate(
        Guid id,
        [FromForm] string name,
        [FromForm] string? description,
        [FromForm] WallpaperStyle wallpaperStyle,
        [FromForm] bool useDesktopImageForLockScreen,
        [FromForm] bool isActive,
        [FromForm] bool removeLockScreenImage,
        IFormFile? desktopImage,
        IFormFile? lockScreenImage,
        CancellationToken ct)
    {
        await using var desktopStream = desktopImage?.OpenReadStream();
        await using var lockStream = lockScreenImage?.OpenReadStream();

        var input = new UpdateWallpaperTemplateInput(
            Name: name,
            Description: description,
            WallpaperStyle: wallpaperStyle,
            UseDesktopImageForLockScreen: useDesktopImageForLockScreen,
            IsActive: isActive,
            DesktopFileName: desktopImage?.FileName,
            DesktopContentType: desktopImage?.ContentType,
            DesktopStream: desktopStream,
            LockScreenFileName: lockScreenImage?.FileName,
            LockScreenContentType: lockScreenImage?.ContentType,
            LockScreenStream: lockStream,
            RemoveLockScreenImage: removeLockScreenImage
        );

        var updated = await _wallpaperService.UpdateWallpaperTemplateAsync(id, input, ct);
        return Ok(updated);
    }

    [HttpDelete("templates/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteTemplate(Guid id, CancellationToken ct)
    {
        await _wallpaperService.DeleteWallpaperTemplateAsync(id, ct);
        return NoContent();
    }

    // --- Screen Lock Templates ---

    [HttpGet("screen-lock-templates")]
    [ProducesResponseType(typeof(List<ScreenLockTemplateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetScreenLockTemplates(CancellationToken ct)
    {
        var result = await _wallpaperService.GetScreenLockTemplatesAsync(ct);
        return Ok(result);
    }

    [HttpPost("screen-lock-templates")]
    [ProducesResponseType(typeof(ScreenLockTemplateDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateScreenLockTemplate([FromBody] CreateScreenLockTemplateRequest request, CancellationToken ct)
    {
        var created = await _wallpaperService.CreateScreenLockTemplateAsync(request, ct);
        return CreatedAtAction(nameof(GetScreenLockTemplates), new { id = created.Id }, created);
    }

    [HttpPut("screen-lock-templates/{id:guid}")]
    [ProducesResponseType(typeof(ScreenLockTemplateDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateScreenLockTemplate(Guid id, [FromBody] UpdateScreenLockTemplateRequest request, CancellationToken ct)
    {
        var updated = await _wallpaperService.UpdateScreenLockTemplateAsync(id, request, ct);
        return Ok(updated);
    }

    [HttpDelete("screen-lock-templates/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteScreenLockTemplate(Guid id, CancellationToken ct)
    {
        await _wallpaperService.DeleteScreenLockTemplateAsync(id, ct);
        return NoContent();
    }

    // --- Rules & Device Status ---

    [HttpGet("rules")]
    [ProducesResponseType(typeof(List<DeviceConfigurationRuleDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRules(
        [FromQuery] ConfigurationRuleType? ruleType,
        [FromQuery] ConfigurationTargetType? targetType,
        CancellationToken ct)
    {
        var result = await _wallpaperService.GetRulesAsync(ruleType, targetType, ct);
        return Ok(result);
    }

    [HttpPost("rules/apply")]
    [ProducesResponseType(typeof(DeviceConfigurationRuleDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ApplyRule([FromBody] ApplyConfigurationRuleRequest request, CancellationToken ct)
    {
        var result = await _wallpaperService.ApplyRuleAsync(request, ct);
        return Ok(result);
    }

    [HttpDelete("rules/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveRule(Guid id, CancellationToken ct)
    {
        await _wallpaperService.RemoveRuleAsync(id, ct);
        return NoContent();
    }

    [HttpPost("devices/{deviceId:guid}/reset")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetDevice(Guid deviceId, [FromBody] ResetDevicePolicyRequest request, CancellationToken ct)
    {
        await _wallpaperService.ResetDeviceAsync(deviceId, request, ct);
        return NoContent();
    }

    [HttpPost("devices/{deviceId:guid}/repush")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RepushDevice(Guid deviceId, CancellationToken ct)
    {
        await _wallpaperService.RepushDeviceAsync(deviceId, ct);
        return NoContent();
    }

    [HttpGet("devices/status")]
    [ProducesResponseType(typeof(PagedDevicePolicyStatusResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeviceStatuses(
        [FromQuery] string? search,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? deviceId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var result = await _wallpaperService.GetDeviceStatusesAsync(search, departmentId, deviceId, page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("departments")]
    [ProducesResponseType(typeof(List<DepartmentLookupDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDepartments(CancellationToken ct)
    {
        var result = await _wallpaperService.GetDepartmentsAsync(ct);
        return Ok(result);
    }
}
