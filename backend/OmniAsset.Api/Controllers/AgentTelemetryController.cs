using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using OmniAsset.Api.Hubs;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Application.Services;

namespace OmniAsset.Api.Controllers;

[ApiController]
[Route("api/v1/agent")]
[AllowAnonymous]
public class AgentTelemetryController : ControllerBase
{
    private readonly IEnrollmentService _enrollmentService;
    private readonly IOrgEnrollmentService _orgEnrollmentService;
    private readonly IHeartbeatService _heartbeatService;
    private readonly IWallpaperModuleService _wallpaperService;
    private readonly IInactivityLockService _inactivityLockService;
    private readonly IConfiguration _configuration;
    private readonly IHubContext<DeviceHub> _hubContext;
    private readonly ILogger<AgentTelemetryController> _logger;

    public AgentTelemetryController(
        IEnrollmentService enrollmentService,
        IOrgEnrollmentService orgEnrollmentService,
        IHeartbeatService heartbeatService,
        IWallpaperModuleService wallpaperService,
        IInactivityLockService inactivityLockService,
        IConfiguration configuration,
        IHubContext<DeviceHub> hubContext,
        ILogger<AgentTelemetryController> logger)
    {
        _enrollmentService = enrollmentService;
        _orgEnrollmentService = orgEnrollmentService;
        _heartbeatService = heartbeatService;
        _wallpaperService = wallpaperService;
        _inactivityLockService = inactivityLockService;
        _configuration = configuration;
        _hubContext = hubContext;
        _logger = logger;
    }

    [HttpGet("validate-token")]
    [ProducesResponseType(typeof(TokenValidationResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ValidateToken([FromQuery] string token)
    {
        var result = await _enrollmentService.ValidateTokenAsync(token);
        return Ok(result);
    }

    [HttpGet("companies")]
    [ProducesResponseType(typeof(List<AuthorizedCompanyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAuthorizedCompanies()
    {
        var result = await _enrollmentService.GetAuthorizedCompaniesAsync();
        return Ok(result);
    }

    [HttpPost("enroll")]
    [EnableRateLimiting("agent-enroll")]
    [ProducesResponseType(typeof(AgentEnrollmentResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Enroll([FromBody] AgentEnrollmentRequest request)
    {
        _logger.LogInformation("Agent enrollment request received for hostname '{Hostname}'", request.Hostname);
        var response = await _enrollmentService.EnrollAgentAsync(request);

        // Notify tenant live dashboard via SignalR
        await _hubContext.Clients.Group($"Tenant_{response.TenantId}")
            .SendAsync("DeviceEnrolled", new {
                deviceId = response.DeviceId,
                hostname = request.Hostname,
                custodian = response.RegisteredEmployeeName,
                assetTag = response.BoundAssetTag
            });

        return Ok(response);
    }

    [HttpPost("auto-enroll")]
    [EnableRateLimiting("agent-enroll")]
    [ProducesResponseType(typeof(AgentAutoEnrollResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> AutoEnroll([FromBody] AgentAutoEnrollRequest request, CancellationToken ct)
    {
        _logger.LogInformation("Agent auto-enrollment request received for hostname '{Hostname}'", request.Hostname);
        var response = await _orgEnrollmentService.AutoEnrollAsync(request, ct);

        await _hubContext.Clients.Group($"Tenant_{response.TenantId}")
            .SendAsync("DeviceEnrolled", new
            {
                deviceId = response.DeviceId,
                hostname = request.Hostname,
                custodian = (string?)null,
                assetTag = (string?)null
            }, ct);

        return Ok(response);
    }

    [HttpPost("heartbeat")]
    [ProducesResponseType(typeof(AgentHeartbeatResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Heartbeat(
        [FromHeader(Name = "X-Device-Id")] Guid? deviceId,
        [FromHeader(Name = "X-Device-Secret")] string? deviceSecret,
        [FromBody] AgentHeartbeatRequest request)
    {
        if (!deviceId.HasValue || string.IsNullOrWhiteSpace(deviceSecret))
        {
            return Unauthorized(new { error = "Headers 'X-Device-Id' and 'X-Device-Secret' are required." });
        }

        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var response = await _heartbeatService.ProcessHeartbeatAsync(deviceId.Value, deviceSecret, request, clientIp);

        return Ok(response);
    }

    // --- Wallpaper & Screen Lock Agent Endpoints ---

    [HttpGet("wallpapers/effective")]
    [HttpGet("/api/agent/wallpapers/effective")]
    [EnableRateLimiting("agent-poll")]
    [ProducesResponseType(typeof(AgentEffectivePolicyResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> GetEffectiveWallpaperPolicy(
        [FromHeader(Name = "X-Device-Id")] Guid? deviceId,
        [FromHeader(Name = "X-Device-Secret")] string? deviceSecret,
        CancellationToken ct)
    {
        if (!deviceId.HasValue || string.IsNullOrWhiteSpace(deviceSecret))
            return Unauthorized(new { error = "Headers 'X-Device-Id' and 'X-Device-Secret' are required." });

        var device = await _enrollmentService.ValidateDeviceCredentialsAsync(deviceId.Value, deviceSecret);
        var effective = await _wallpaperService.GetEffectivePolicyForDeviceAsync(device, ct);
        if (effective == null)
            return NoContent();

        return Ok(effective);
    }

    [HttpGet("wallpapers/templates/{id:guid}/download/{kind}")]
    [HttpGet("/api/agent/wallpapers/templates/{id:guid}/download/{kind}")]
    [EnableRateLimiting("agent-poll")]
    public async Task<IActionResult> DownloadWallpaperTemplate(
        Guid id,
        string kind,
        [FromHeader(Name = "X-Device-Id")] Guid? deviceId,
        [FromHeader(Name = "X-Device-Secret")] string? deviceSecret,
        CancellationToken ct)
    {
        if (!deviceId.HasValue || string.IsNullOrWhiteSpace(deviceSecret))
            return Unauthorized(new { error = "Headers 'X-Device-Id' and 'X-Device-Secret' are required." });

        var device = await _enrollmentService.ValidateDeviceCredentialsAsync(deviceId.Value, deviceSecret);
        var (stream, contentType, fileName) = await _wallpaperService.OpenTemplateDownloadForDeviceAsync(device, id, kind, ct);
        return File(stream, contentType, fileName);
    }

    [HttpPost("wallpapers/status")]
    [HttpPost("/api/agent/wallpapers/status")]
    [EnableRateLimiting("agent-poll")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReportWallpaperStatus(
        [FromHeader(Name = "X-Device-Id")] Guid? deviceId,
        [FromHeader(Name = "X-Device-Secret")] string? deviceSecret,
        [FromBody] AgentWallpaperStatusReportRequest request,
        CancellationToken ct)
    {
        if (!deviceId.HasValue || string.IsNullOrWhiteSpace(deviceSecret))
            return Unauthorized(new { error = "Headers 'X-Device-Id' and 'X-Device-Secret' are required." });

        var device = await _enrollmentService.ValidateDeviceCredentialsAsync(deviceId.Value, deviceSecret);
        var broadcast = await _wallpaperService.ReportDeviceStatusAsync(device, request, ct);

        if (_configuration.GetValue("Features:EnableSignalRLiveUpdates", true))
        {
            await _hubContext.Clients.Group($"Tenant_{device.TenantId}")
                .SendAsync("WallpaperDeviceStatusUpdated", broadcast, ct);
        }

        return Ok(new { success = true });
    }

    // --- Inactivity Lock & Offline Unlock Sync Endpoints ---

    [HttpGet("inactivity-lock/sync")]
    [HttpGet("/api/agent/inactivity-lock/sync")]
    [EnableRateLimiting("agent-poll")]
    [ProducesResponseType(typeof(AgentInactivityLockSyncDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInactivityLockSync(
        [FromHeader(Name = "X-Device-Id")] Guid? deviceId,
        [FromHeader(Name = "X-Device-Secret")] string? deviceSecret,
        CancellationToken ct)
    {
        if (!deviceId.HasValue || string.IsNullOrWhiteSpace(deviceSecret))
            return Unauthorized(new { error = "Headers 'X-Device-Id' and 'X-Device-Secret' are required." });

        var device = await _enrollmentService.ValidateDeviceCredentialsAsync(deviceId.Value, deviceSecret);
        var sync = await _inactivityLockService.GetAgentSyncAsync(device, ct);
        return Ok(sync);
    }

    [HttpPost("inactivity-lock/event")]
    [HttpPost("/api/agent/inactivity-lock/event")]
    [EnableRateLimiting("agent-poll")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReportInactivityLockEvent(
        [FromHeader(Name = "X-Device-Id")] Guid? deviceId,
        [FromHeader(Name = "X-Device-Secret")] string? deviceSecret,
        [FromBody] AgentInactivityLockEventRequest request,
        CancellationToken ct)
    {
        if (!deviceId.HasValue || string.IsNullOrWhiteSpace(deviceSecret))
            return Unauthorized(new { error = "Headers 'X-Device-Id' and 'X-Device-Secret' are required." });

        var device = await _enrollmentService.ValidateDeviceCredentialsAsync(deviceId.Value, deviceSecret);
        await _inactivityLockService.ReportAgentEventAsync(device, request, ct);
        return Ok(new { success = true });
    }
}
