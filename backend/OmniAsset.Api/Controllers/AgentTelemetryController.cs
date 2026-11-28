using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
    private readonly IHeartbeatService _heartbeatService;
    private readonly IHubContext<DeviceHub> _hubContext;
    private readonly ILogger<AgentTelemetryController> _logger;

    public AgentTelemetryController(
        IEnrollmentService enrollmentService,
        IHeartbeatService heartbeatService,
        IHubContext<DeviceHub> hubContext,
        ILogger<AgentTelemetryController> logger)
    {
        _enrollmentService = enrollmentService;
        _heartbeatService = heartbeatService;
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
}
