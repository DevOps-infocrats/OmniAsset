using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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

    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ApproveDevice(Guid id, [FromServices] IOrgEnrollmentService orgEnrollmentService, CancellationToken ct)
    {
        await orgEnrollmentService.ApproveDeviceAsync(id, ct);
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
    private readonly IOrgEnrollmentService _orgEnrollmentService;
    private readonly IHostEnvironment _env;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DeviceEnrollmentController> _logger;

    public DeviceEnrollmentController(
        IEnrollmentService enrollmentService,
        IOrgEnrollmentService orgEnrollmentService,
        IHostEnvironment env,
        IConfiguration configuration,
        ILogger<DeviceEnrollmentController> logger)
    {
        _enrollmentService = enrollmentService;
        _orgEnrollmentService = orgEnrollmentService;
        _env = env;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet("org-key/status")]
    [ProducesResponseType(typeof(OrgEnrollmentKeyStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrgKeyStatus(CancellationToken ct)
    {
        return Ok(await _orgEnrollmentService.GetOrgKeyStatusAsync(ct));
    }

    [HttpPost("org-key/rotate")]
    [ProducesResponseType(typeof(OrgEnrollmentKeyStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> RotateOrgKey(CancellationToken ct)
    {
        return Ok(await _orgEnrollmentService.RotateOrgKeyAsync(ct));
    }

    [HttpPost("org-key/settings")]
    [ProducesResponseType(typeof(OrgEnrollmentKeyStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateOrgKeySettings([FromBody] UpdateOrgEnrollmentKeySettingsRequest request, CancellationToken ct)
    {
        return Ok(await _orgEnrollmentService.UpdateOrgKeySettingsAsync(request, ct));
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

    [HttpGet("agent-package/zip")]
    public Task<IActionResult> DownloadAgentZip(CancellationToken ct)
        => BuildAgentZipPackageAsync(() => _orgEnrollmentService.EnsureAndGetOrgKeyForPackagingAsync(ct));

    [HttpGet("~/api/v1/public/agent-package/zip")]
    [AllowAnonymous]
    [EnableRateLimiting("agent-enroll")]
    public Task<IActionResult> DownloadPublicAgentZip([FromQuery] string? orgKey, CancellationToken ct)
        => BuildAgentZipPackageAsync(() => _orgEnrollmentService.EnsureAndGetOrgKeyForPublicPackagingAsync(orgKey, ct));

    private async Task<IActionResult> BuildAgentZipPackageAsync(Func<Task<string>> resolveOrgKey)
    {
        var publishDir = ResolveAgentPublishDirectory();
        var agentExe = publishDir == null ? null : Path.Combine(publishDir, "OmniAsset.Agent.exe");
        if (publishDir == null || agentExe == null || !System.IO.File.Exists(agentExe))
        {
            _logger.LogError("Agent ZIP packaging failed: OmniAsset.Agent.exe not found in '{PublishDir}'.", publishDir ?? "<unresolved>");
            return NotFound(new
            {
                message = "Windows Agent win-x64 artifacts are not published yet. Run agent/scripts/publish-agent.ps1."
            });
        }

        var helperExe = Path.Combine(publishDir, "OmniAsset.WallpaperHelper.exe");
        if (!System.IO.File.Exists(helperExe))
        {
            _logger.LogError("Agent ZIP packaging failed: OmniAsset.WallpaperHelper.exe not found in '{PublishDir}'.", publishDir);
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                message = "Windows Agent win-x64 artifacts are incomplete (missing OmniAsset.WallpaperHelper.exe). Run agent/scripts/publish-agent.ps1."
            });
        }

        var scriptsDir = ResolveAgentScriptsDirectory(publishDir);
        var installScriptPath = scriptsDir == null ? null : Path.Combine(scriptsDir, "install-agent.ps1");
        if (scriptsDir == null || installScriptPath == null || !System.IO.File.Exists(installScriptPath))
        {
            _logger.LogError("Agent ZIP packaging failed: scripts/install-agent.ps1 not found (resolved scriptsDir='{ScriptsDir}', publishDir='{PublishDir}').", scriptsDir ?? "<unresolved>", publishDir);
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                message = "Windows Agent packaging failed: scripts/install-agent.ps1 is missing on the server. Copy agent/scripts to the server or set AgentArtifacts:ScriptsDirectory."
            });
        }

        var orgKey = await resolveOrgKey();

        var effectiveScheme = Request.Headers["X-Forwarded-Proto"].FirstOrDefault()?.Split(',').FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(effectiveScheme))
            effectiveScheme = Request.Scheme;

        var serverOrigin = ResolvePackagingServerUrl(
            _configuration,
            effectiveScheme,
            Request.Host.Value,
            _env.IsDevelopment(),
            out var isLoopback);

        if (isLoopback)
        {
            _logger.LogWarning("Agent ZIP packaged with loopback ServerUrl ({Url}). Set AgentPackaging:PublicServerUrl for multi-PC rollout.", serverOrigin);
        }
        else
        {
            _logger.LogInformation("Agent ZIP packaged with ServerUrl {Url}", serverOrigin);
        }

        var allowInsecureHttp = (_env.IsDevelopment() || _configuration.GetValue("AgentPackaging:AllowInsecureHttpInDev", false))
            && serverOrigin.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

        Response.Headers.CacheControl = "no-store";
        var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var filePath in Directory.GetFiles(publishDir, "*", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileName(filePath);
                if (fileName.Equals("appsettings.json", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Equals("appsettings.Development.json", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Equals("install.bat", StringComparison.OrdinalIgnoreCase) ||
                    fileName.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                    continue;

                archive.CreateEntryFromFile(filePath, fileName, CompressionLevel.Fastest);
            }

            // Include pre-configured zero-token appsettings.json (no admin/DB/JWT/device secrets)
            var appSettingsJson = JsonSerializer.Serialize(new
            {
                ServerUrl = serverOrigin,
                OrgEnrollmentKey = orgKey,
                AutoEnroll = true,
                AllowInsecureHttpInDev = allowInsecureHttp
            }, new JsonSerializerOptions { WriteIndented = true });
            var cfgEntry = archive.CreateEntry("appsettings.json", CompressionLevel.Fastest);
            using (var cfgStream = cfgEntry.Open())
            using (var writer = new StreamWriter(cfgStream, Encoding.UTF8))
            {
                writer.Write(appSettingsJson);
            }

            // Include one-click install.bat at ZIP root
            const string installBat = """
                @echo off
                setlocal
                net session >nul 2>&1
                if not %ERRORLEVEL%==0 (
                    echo [ERROR] Administrator privileges are required.
                    echo         Right-click install.bat and choose "Run as administrator".
                    pause
                    exit /b 1
                )
                set "PS_SCRIPT=%~dp0scripts\install-agent.ps1"
                if not exist "%PS_SCRIPT%" set "PS_SCRIPT=%~dp0install-agent.ps1"
                if not exist "%PS_SCRIPT%" (
                    echo [ERROR] Could not find scripts\install-agent.ps1 next to install.bat.
                    echo         Right-click the .zip -^> Extract All to C:\Temp\OmniAsset-Agent and run install.bat as Administrator.
                    pause
                    exit /b 1
                )
                echo [INFO] Installing OmniAsset Endpoint Agent...
                powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%PS_SCRIPT%"
                set "EXIT_CODE=%ERRORLEVEL%"
                if not %EXIT_CODE%==0 (
                    echo [ERROR] Installation failed with exit code %EXIT_CODE%.
                    pause
                    exit /b %EXIT_CODE%
                )
                echo [OK] OmniAsset Endpoint Agent installed and running.
                timeout /t 3 /nobreak >nul
                exit /b 0
                """;
            var batEntry = archive.CreateEntry("install.bat", CompressionLevel.Fastest);
            using (var batStream = batEntry.Open())
            using (var batWriter = new StreamWriter(batStream, Encoding.ASCII))
            {
                batWriter.Write(installBat.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            }

            // Include lifecycle scripts with normalized forward-slash paths
            archive.CreateEntryFromFile(installScriptPath, "scripts/install-agent.ps1", CompressionLevel.Fastest);
            var uninstallScriptPath = Path.Combine(scriptsDir, "uninstall-agent.ps1");
            if (System.IO.File.Exists(uninstallScriptPath))
                archive.CreateEntryFromFile(uninstallScriptPath, "scripts/uninstall-agent.ps1", CompressionLevel.Fastest);
        }

        ms.Position = 0;
        return File(ms, "application/zip", "OmniAsset-Agent-win-x64.zip");
    }

    [HttpGet("agent-package/exe")]
    public IActionResult DownloadAgentExe()
    {
        var publishDir = ResolveAgentPublishDirectory();
        var agentExe = publishDir == null ? null : Path.Combine(publishDir, "OmniAsset.Agent.exe");
        if (publishDir == null || agentExe == null || !System.IO.File.Exists(agentExe))
        {
            return NotFound(new
            {
                message = "OmniAsset.Agent.exe (win-x64) is not published yet. Run agent/scripts/publish-agent.ps1."
            });
        }

        var info = new FileInfo(agentExe);
        if (info.Length < 1024)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "Published OmniAsset.Agent.exe is invalid or empty."
            });
        }

        Response.Headers.CacheControl = "no-store";
        return PhysicalFile(agentExe, "application/octet-stream", "OmniAsset.Agent.exe", enableRangeProcessing: true);
    }

    private string? ResolveAgentPublishDirectory()
    {
        var configured = _configuration["AgentArtifacts:Directory"] ?? _configuration["AgentPackaging:PublishDir"];
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
            return configured;

        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(_env.ContentRootPath, "agent", "publish", "win-x64")),
            Path.GetFullPath(Path.Combine(_env.ContentRootPath, "..", "..", "agent", "publish", "win-x64")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "agent", "publish", "win-x64"))
        };

        return candidates.FirstOrDefault(Directory.Exists);
    }

    private string? ResolveAgentScriptsDirectory(string? publishDir)
    {
        var configured = _configuration["AgentArtifacts:ScriptsDirectory"];
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
            return configured;

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(publishDir))
            candidates.Add(Path.Combine(publishDir, "scripts"));
        candidates.Add(Path.GetFullPath(Path.Combine(_env.ContentRootPath, "agent", "scripts")));
        candidates.Add(Path.GetFullPath(Path.Combine(_env.ContentRootPath, "..", "..", "agent", "scripts")));
        candidates.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "agent", "scripts")));

        return candidates.FirstOrDefault(Directory.Exists);
    }

    public static string ResolvePackagingServerUrl(
        IConfiguration configuration,
        string requestScheme,
        string? requestHost,
        bool isDevelopment,
        out bool isLoopback,
        Func<string?>? lanIpResolver = null)
    {
        var allowInsecureHttpConfig = configuration.GetValue("AgentPackaging:AllowInsecureHttpInDev", false);

        var configured = configuration["AgentPackaging:PublicServerUrl"]?.Trim();
        if (!string.IsNullOrWhiteSpace(configured) && Uri.TryCreate(configured, UriKind.Absolute, out var cfgUri))
        {
            var cfgIsLoopback = IsLoopbackHost(cfgUri.Host);
            if (isDevelopment || !cfgIsLoopback)
            {
                isLoopback = cfgIsLoopback;
                if (!isDevelopment && !cfgIsLoopback && !allowInsecureHttpConfig &&
                    cfgUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase))
                {
                    var httpsBuilder = new UriBuilder(cfgUri) { Scheme = "https", Port = cfgUri.IsDefaultPort ? 443 : cfgUri.Port };
                    return httpsBuilder.Uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
                }
                return configured.TrimEnd('/');
            }
        }

        var fallbackOrigin = $"{(string.IsNullOrWhiteSpace(requestScheme) ? "http" : requestScheme)}://{(string.IsNullOrWhiteSpace(requestHost) ? "localhost:5117" : requestHost)}";
        if (Uri.TryCreate(fallbackOrigin, UriKind.Absolute, out var reqUri))
        {
            if (!IsLoopbackHost(reqUri.Host))
            {
                isLoopback = false;
                if (!isDevelopment && !allowInsecureHttpConfig &&
                    reqUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase))
                {
                    var httpsBuilder = new UriBuilder(reqUri) { Scheme = "https", Port = reqUri.IsDefaultPort ? 443 : reqUri.Port };
                    return httpsBuilder.Uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
                }
                return fallbackOrigin.TrimEnd('/');
            }

            if (isDevelopment)
            {
                var lanIp = (lanIpResolver ?? GetPrimaryLanIPv4)();
                if (!string.IsNullOrWhiteSpace(lanIp))
                {
                    var portPart = reqUri.IsDefaultPort ? string.Empty : $":{reqUri.Port}";
                    isLoopback = false;
                    return $"{reqUri.Scheme}://{lanIp}{portPart}";
                }
            }
        }

        isLoopback = true;
        return fallbackOrigin.TrimEnd('/');
    }

    private static bool IsLoopbackHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
        || host.Equals("::1", StringComparison.OrdinalIgnoreCase)
        || host.Equals("[::1]", StringComparison.OrdinalIgnoreCase);

    private static string? GetPrimaryLanIPv4()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    continue;

                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ua.Address))
                        continue;

                    var ip = ua.Address.ToString();
                    if (!ip.StartsWith("169.254.", StringComparison.Ordinal))
                        return ip;
                }
            }
        }
        catch { /* ignore enumeration errors */ }
        return null;
    }
}
