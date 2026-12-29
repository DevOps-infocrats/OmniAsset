using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using OmniAsset.Agent.Models;
using OmniAsset.Agent.Services;

namespace OmniAsset.Agent;

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly CredentialVault _vault;
    private readonly InventoryCollector _inventoryCollector;
    private readonly LocationCollector _locationCollector;
    private readonly WallpaperPolicyService _wallpaperPolicyService;
    private readonly InactivityLockAgentService _inactivityLockService;
    private readonly IConfiguration _configuration;
    private readonly HttpClient _httpClient;

    public Worker(
        ILogger<Worker> logger,
        CredentialVault vault,
        InventoryCollector inventoryCollector,
        LocationCollector locationCollector,
        WallpaperPolicyService wallpaperPolicyService,
        InactivityLockAgentService inactivityLockService,
        IConfiguration configuration)
    {
        _logger = logger;
        _vault = vault;
        _inventoryCollector = inventoryCollector;
        _locationCollector = locationCollector;
        _wallpaperPolicyService = wallpaperPolicyService;
        _inactivityLockService = inactivityLockService;
        _configuration = configuration;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("OmniAsset Agent started. System architecture: {Arch}", Environment.Is64BitOperatingSystem ? "x64" : "x86");

        var wallpaperTask = RunWallpaperPolicyLoopAsync(stoppingToken);
        var inactivityLockTask = RunInactivityLockLoopAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var creds = _vault.LoadCredentials();
            if (creds == null)
            {
                creds = await TryAutoEnrollFromConfigAsync(stoppingToken);
            }
            if (creds == null)
            {
                _logger.LogWarning("Agent is NOT enrolled. Run 'OmniAsset.Agent.exe enroll --server <URL> --token <TOKEN>' or configure appsettings.json OrgEnrollmentKey.");
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                continue;
            }

            try
            {
                await RunHeartbeatCycleAsync(creds, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in agent heartbeat cycle: {Message}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }

        await wallpaperTask;
        await inactivityLockTask;
        _logger.LogInformation("OmniAsset Agent service stopped gracefully.");
    }

    private async Task<AgentCredentials?> TryAutoEnrollFromConfigAsync(CancellationToken ct)
    {
        var autoEnroll = _configuration.GetValue("AutoEnroll", false);
        var serverUrl = _configuration["ServerUrl"]?.Trim().TrimEnd('/');
        var orgKey = _configuration["OrgEnrollmentKey"]?.Trim();
        var allowInsecure = _configuration.GetValue("AllowInsecureHttpInDev", false);

        if (!autoEnroll || string.IsNullOrWhiteSpace(serverUrl) || string.IsNullOrWhiteSpace(orgKey))
            return null;

        if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out var uri) ||
            (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
             !(allowInsecure && uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))))
        {
            _logger.LogWarning("Auto-enroll skipped: HTTPS is required for ServerUrl '{Url}'.", serverUrl);
            return null;
        }

        try
        {
            var inv = _inventoryCollector.CollectInventory();
            var payload = new AgentAutoEnrollPayload(
                orgKey, inv.Hostname, inv.OperatingSystem, inv.OsVersion, inv.OsBuild, inv.Architecture,
                inv.CpuName, inv.CpuCores, inv.LogicalProcessors, inv.TotalRamBytes, inv.DiskCapacityGb,
                inv.DiskFreeSpaceGb, inv.PrimaryIpAddress, inv.MacAddress, inv.SystemSerialNumber,
                inv.BiosVersion, inv.AgentVersion, inv.Drives, inv.MemoryModules);

            using var resp = await _httpClient.PostAsJsonAsync($"{serverUrl}/api/v1/agent/auto-enroll", payload, ct);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Auto-enroll returned HTTP {Code}.", resp.StatusCode);
                return null;
            }

            var result = await resp.Content.ReadFromJsonAsync<AgentAutoEnrollResult>(cancellationToken: ct);
            if (result == null) return null;

            var creds = new AgentCredentials
            {
                ServerUrl = serverUrl,
                DeviceId = result.DeviceId,
                TenantId = result.TenantId,
                DeviceSecret = result.DeviceSecret,
                HeartbeatIntervalSeconds = result.HeartbeatIntervalSeconds,
                LocationIntervalMinutes = result.LocationIntervalMinutes,
                LocationReportingEnabled = result.LocationReportingEnabled,
                AllowIpGeolocationFallback = result.AllowIpGeolocationFallback,
                EnrolledAtUtc = DateTime.UtcNow
            };
            _vault.SaveCredentials(creds);
            _logger.LogInformation("Auto-enrolled endpoint into tenant {TenantId} (DeviceId={DeviceId}, Status={Status}).", creds.TenantId, creds.DeviceId, result.Status);
            return creds;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Auto-enroll attempt failed: {Message}", ex.Message);
            return null;
        }
    }

    private async Task RunWallpaperPolicyLoopAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = Math.Max(30, _configuration.GetValue("WallpaperPollIntervalSeconds", 45));
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));

        do
        {
            var creds = _vault.LoadCredentials();
            if (creds != null)
            {
                try
                {
                    await _wallpaperPolicyService.SyncOnceAsync(creds, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Wallpaper policy sync failed: {Message}", ex.Message);
                }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunInactivityLockLoopAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            var creds = _vault.LoadCredentials();
            if (creds != null)
            {
                try
                {
                    await _inactivityLockService.TickAsync(creds, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Inactivity lock evaluation failed: {Message}", ex.Message);
                }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunHeartbeatCycleAsync(AgentCredentials creds, CancellationToken stoppingToken)
    {
        int intervalSeconds = creds.HeartbeatIntervalSeconds > 0 ? creds.HeartbeatIntervalSeconds : 60;
        int failureCount = 0;
        var nextLocationSampleUtc = DateTime.MinValue;
        LocationSample? pendingLocation = null;
        var locationPendingDelivery = false;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var (cpu, ram, disk) = _inventoryCollector.CollectUtilizationMetrics();
                var inv = _inventoryCollector.CollectInventory();

                var locationIntervalMinutes = Math.Max(5, creds.LocationIntervalMinutes);
                if (creds.LocationReportingEnabled && DateTime.UtcNow >= nextLocationSampleUtc)
                {
                    nextLocationSampleUtc = DateTime.UtcNow.AddMinutes(locationIntervalMinutes);
                    pendingLocation = await _locationCollector.GetLocationSampleAsync(
                        creds.AllowIpGeolocationFallback,
                        stoppingToken);
                    locationPendingDelivery = pendingLocation != null;
                }

                var payload = new AgentHeartbeatPayload(
                    TimestampUtc: DateTime.UtcNow,
                    CpuUsagePercent: cpu,
                    RamUsagePercent: ram,
                    DiskUsagePercent: disk,
                    ActiveIpAddress: inv.PrimaryIpAddress,
                    UptimeSeconds: Environment.TickCount64 / 1000,
                    Location: creds.LocationReportingEnabled && locationPendingDelivery ? pendingLocation : null,
                    Inventory: inv
                );

                var url = $"{creds.ServerUrl.TrimEnd('/')}/api/v1/agent/heartbeat";
                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Add("X-Device-Id", creds.DeviceId.ToString());
                request.Headers.Add("X-Device-Secret", creds.DeviceSecret);
                request.Content = JsonContent.Create(payload);

                using var response = await _httpClient.SendAsync(request, stoppingToken);

                if (response.IsSuccessStatusCode)
                {
                    failureCount = 0;
                    var result = await response.Content.ReadFromJsonAsync<HeartbeatResult>(cancellationToken: stoppingToken);
                    if (payload.Location != null)
                        locationPendingDelivery = false;

                    if (result != null)
                    {
                        var settingsChanged = false;
                        if (result.NextHeartbeatIntervalSeconds > 0 && result.NextHeartbeatIntervalSeconds != intervalSeconds)
                        {
                            intervalSeconds = result.NextHeartbeatIntervalSeconds;
                            creds.HeartbeatIntervalSeconds = intervalSeconds;
                            settingsChanged = true;
                        }

                        if (result.NextLocationIntervalMinutes > 0 &&
                            result.NextLocationIntervalMinutes != creds.LocationIntervalMinutes)
                        {
                            creds.LocationIntervalMinutes = Math.Max(5, result.NextLocationIntervalMinutes);
                            nextLocationSampleUtc = DateTime.MinValue;
                            settingsChanged = true;
                        }

                        if (result.LocationReportingEnabled != creds.LocationReportingEnabled)
                        {
                            creds.LocationReportingEnabled = result.LocationReportingEnabled;
                            nextLocationSampleUtc = DateTime.MinValue;
                            if (!creds.LocationReportingEnabled)
                            {
                                pendingLocation = null;
                                locationPendingDelivery = false;
                            }
                            settingsChanged = true;
                        }

                        if (result.AllowIpGeolocationFallback != creds.AllowIpGeolocationFallback)
                        {
                            creds.AllowIpGeolocationFallback = result.AllowIpGeolocationFallback;
                            nextLocationSampleUtc = DateTime.MinValue;
                            settingsChanged = true;
                        }

                        if (settingsChanged)
                            _vault.SaveCredentials(creds);
                    }

                    _logger.LogInformation(
                        "Heartbeat transmitted successfully. CPU: {Cpu}%, RAM: {Ram}%, Disk: {Disk}%, Next in {Sec}s",
                        cpu,
                        ram,
                        disk,
                        intervalSeconds);
                }
                else if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized || response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                {
                    _logger.LogCritical("Device credentials have been REVOKED by tenant administrator (HTTP {Code}). Agent entering dormant state.", response.StatusCode);
                    // Switch to long dormant poll until re-enrolled
                    await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
                    continue;
                }
                else
                {
                    failureCount++;
                    var backoffSeconds = GetBackoffSeconds(failureCount);
                    _logger.LogWarning(
                        "Heartbeat rejected with HTTP {Code}. Retrying in {Sec}s.",
                        response.StatusCode,
                        backoffSeconds);
                    await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), stoppingToken);
                    continue;
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                failureCount++;
                int backoffSec = GetBackoffSeconds(failureCount);
                _logger.LogWarning("Network outage or connection failure ({Message}). Retrying in {Sec}s...", ex.Message, backoffSec);
                await Task.Delay(TimeSpan.FromSeconds(backoffSec), stoppingToken);
                continue;
            }

            await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), stoppingToken);
        }
    }

    private static int GetBackoffSeconds(int failureCount)
    {
        var exponentialSeconds = Math.Min(300, 5 * (1 << Math.Min(failureCount, 6)));
        var jitter = Random.Shared.NextDouble() * 0.4 + 0.8;
        return Math.Max(1, (int)Math.Round(exponentialSeconds * jitter));
    }
}
