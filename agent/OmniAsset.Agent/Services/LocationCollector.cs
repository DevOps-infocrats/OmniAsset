using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using OmniAsset.Agent.Models;

namespace OmniAsset.Agent.Services;

public sealed class LocationCollector : IDisposable
{
    private static readonly Guid LatitudeLongitudeReportId = new("7FED806D-0EF8-4F07-80AC-36A0BEAE3134");
    private readonly HttpClient _httpClient;
    private readonly ILogger<LocationCollector> _logger;
    private readonly Func<CancellationToken, Task<(LocationSample? Sample, string? Reason)>>? _windowsLocationOverride;

    public LocationCollector(
        HttpClient httpClient,
        ILogger<LocationCollector> logger,
        Func<CancellationToken, Task<(LocationSample? Sample, string? Reason)>>? windowsLocationOverride = null)
    {
        _httpClient = httpClient;
        _logger = logger;
        _windowsLocationOverride = windowsLocationOverride;
    }

    public void Dispose() => _httpClient.Dispose();

    public async Task<LocationSample?> GetLocationSampleAsync(
        bool allowIpGeolocationFallback,
        CancellationToken cancellationToken = default)
    {
        var (windowsLocation, fallbackReason) = _windowsLocationOverride != null
            ? await _windowsLocationOverride(cancellationToken)
            : await TryGetWindowsLocationWithSessionAsync(cancellationToken);

        if (windowsLocation != null)
        {
            _logger.LogInformation(
                "Location poll succeeded: Source=WindowsLocationApi, AccuracyMeters={Accuracy}",
                windowsLocation.AccuracyMeters?.ToString("F1") ?? "unknown");
            return windowsLocation;
        }

        if (!allowIpGeolocationFallback)
        {
            _logger.LogWarning(
                "Location poll skipped IP fallback (AllowIpGeolocationFallback=false). FallbackReason={Reason}",
                fallbackReason ?? "Unavailable");
            return null;
        }

        try
        {
            var response = await _httpClient.GetFromJsonAsync<IpGeolocationResponse>(
                "https://ipapi.co/json/",
                cancellationToken);

            if (response?.Latitude is not double latitude ||
                response.Longitude is not double longitude ||
                !double.IsFinite(latitude) ||
                !double.IsFinite(longitude) ||
                latitude is < -90 or > 90 ||
                longitude is < -180 or > 180)
            {
                _logger.LogWarning("IP geolocation provider returned no valid coordinates. FallbackReason={Reason}", fallbackReason);
                return null;
            }

            _logger.LogInformation(
                "Location poll used IP fallback: Source=IpGeolocationFallback, AccuracyMeters=null, City={City}, FallbackReason={Reason}",
                response.City ?? "unknown",
                fallbackReason ?? "Unknown");

            return new LocationSample(
                TimestampUtc: DateTime.UtcNow,
                Latitude: latitude,
                Longitude: longitude,
                AccuracyMeters: null,
                Provider: 2,
                City: response.City,
                Country: response.CountryName
            );
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "IP geolocation fallback request failed. FallbackReason={Reason}", fallbackReason);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "IP geolocation provider returned an invalid response.");
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "IP geolocation fallback request timed out.");
        }

        return null;
    }

    private async Task<(LocationSample? Sample, string? Reason)> TryGetWindowsLocationWithSessionAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows())
            return (null, "NonWindowsPlatform");

        // 1. Try active interactive user session first (WinRT Geolocator respects per-user privacy settings in user session)
        string? sessionReason = null;
        var helperPath = Path.Combine(AppContext.BaseDirectory, "OmniAsset.WallpaperHelper.exe");
        if (File.Exists(helperPath))
        {
            var userRes = SessionLauncher.LaunchLocationReadInActiveSession(helperPath, _logger);
            if (userRes != null)
            {
                if (userRes.Latitude is double uLat &&
                    userRes.Longitude is double uLon &&
                    IsValidCoordinates(uLat, uLon) &&
                    DateTime.UtcNow - userRes.CapturedAtUtc <= TimeSpan.FromMinutes(3))
                {
                    var acc = userRes.AccuracyMeters is double a && double.IsFinite(a) && a >= 0 ? a : (double?)null;
                    return (new LocationSample(userRes.CapturedAtUtc, uLat, uLon, acc, Provider: 1), null);
                }

                sessionReason = userRes.Status ?? "NoWifiAdapterOrFix";
            }
        }

        // 2. Direct WinRT Geolocator (High accuracy, 18s cold-scan timeout)
        var (winRtSample, winRtReason) = await TryGetWinRtGeolocatorAsync(ct);
        if (winRtSample != null)
            return (winRtSample, null);

        // 3. Legacy COM ILocation fallback with SetDesiredAccuracy(High) + status wait
        var (comSample, comReason) = TryGetLegacyComLocation();
        if (comSample != null)
            return (comSample, null);

        return (null, sessionReason ?? winRtReason ?? comReason ?? "Session0Blocked");
    }

    private static async Task<(LocationSample? Sample, string? Reason)> TryGetWinRtGeolocatorAsync(CancellationToken ct)
    {
        try
        {
            var access = await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync().AsTask(ct);
            if (access != Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed)
            {
                var reason = access == Windows.Devices.Geolocation.GeolocationAccessStatus.Denied
                    ? "LocationAccessDenied"
                    : "DisabledInWindowsSettings";
                return (null, reason);
            }

            var geolocator = new Windows.Devices.Geolocation.Geolocator
            {
                DesiredAccuracy = Windows.Devices.Geolocation.PositionAccuracy.High
            };

            var pos = await geolocator.GetGeopositionAsync(
                maximumAge: TimeSpan.FromMinutes(2),
                timeout: TimeSpan.FromSeconds(18)).AsTask(ct);

            var lat = pos.Coordinate.Point.Position.Latitude;
            var lon = pos.Coordinate.Point.Position.Longitude;
            if (!IsValidCoordinates(lat, lon))
                return (null, "InvalidCoordinates");

            var acc = double.IsFinite(pos.Coordinate.Accuracy) && pos.Coordinate.Accuracy >= 0
                ? pos.Coordinate.Accuracy
                : (double?)null;

            return (new LocationSample(DateTime.UtcNow, lat, lon, acc, Provider: 1), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (TimeoutException)
        {
            return (null, "Timeout");
        }
        catch (UnauthorizedAccessException)
        {
            return (null, "LocationAccessDenied");
        }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80070005))
        {
            return (null, "Session0Blocked");
        }
        catch
        {
            return (null, "NoWifiAdapterOrFix");
        }
    }

    private (LocationSample? Sample, string? Reason) TryGetLegacyComLocation()
    {
        object? reportObject = null;
        ILocation? location = null;

        try
        {
            location = (ILocation)new NativeLocation();
            var reportType = LatitudeLongitudeReportId;

            try { location.SetDesiredAccuracy(ref reportType, 1 /* HIGH */); } catch { /* best-effort */ }

            // Wait briefly for cold Wi-Fi scan if status is REPORT_RUNNING (4)
            for (int attempt = 0; attempt < 10; attempt++)
            {
                location.GetReportStatus(ref reportType, out var status);
                if (status == 4 /* REPORT_RUNNING */)
                {
                    Thread.Sleep(1500);
                    continue;
                }
                if (status == 2 /* REPORT_ACCESS_DENIED */)
                    return (null, "LocationAccessDenied");
                if (status == 0 /* REPORT_NOT_SUPPORTED */)
                    return (null, "DisabledInWindowsSettings");
                break;
            }

            location.GetReport(ref reportType, out reportObject);
            if (reportObject is not ILatLongReport report)
                return (null, "NoWifiAdapterOrFix");

            report.GetLatitude(out var latitude);
            report.GetLongitude(out var longitude);
            report.GetErrorRadius(out var accuracyMeters);

            if (!IsValidCoordinates(latitude, longitude))
                return (null, "InvalidCoordinates");

            report.GetTimestamp(out var timestamp);
            var timestampUtc = DateTime.UtcNow;
            try
            {
                if (timestamp.Year >= 1601)
                {
                    timestampUtc = new DateTime(
                        timestamp.Year, timestamp.Month, timestamp.Day,
                        timestamp.Hour, timestamp.Minute, timestamp.Second,
                        timestamp.Milliseconds, DateTimeKind.Utc);
                }
            }
            catch (ArgumentOutOfRangeException) { /* fallback to UtcNow */ }

            var acc = double.IsFinite(accuracyMeters) && accuracyMeters >= 0 ? accuracyMeters : (double?)null;
            return (new LocationSample(timestampUtc, latitude, longitude, acc, Provider: 1), null);
        }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80070005))
        {
            return (null, "Session0Blocked");
        }
        catch (COMException)
        {
            return (null, "NoWifiAdapterOrFix");
        }
        catch (InvalidCastException)
        {
            return (null, "NoWifiAdapterOrFix");
        }
        finally
        {
            if (reportObject != null && Marshal.IsComObject(reportObject))
                Marshal.FinalReleaseComObject(reportObject);
            if (location != null && Marshal.IsComObject(location))
                Marshal.FinalReleaseComObject(location);
        }
    }

    private static bool IsValidCoordinates(double lat, double lon) =>
        double.IsFinite(lat) && double.IsFinite(lon) && lat is >= -90 and <= 90 && lon is >= -180 and <= 180;

    private sealed class IpGeolocationResponse
    {
        [JsonPropertyName("latitude")]
        public double? Latitude { get; set; }

        [JsonPropertyName("longitude")]
        public double? Longitude { get; set; }

        [JsonPropertyName("city")]
        public string? City { get; set; }

        [JsonPropertyName("country_name")]
        public string? CountryName { get; set; }
    }

    [ComImport]
    [Guid("E5B8E079-EE6D-4E33-A438-C87F2E959254")]
    [ClassInterface(ClassInterfaceType.None)]
    private class NativeLocation { }

    [ComImport]
    [Guid("AB2ECE69-56D9-4F28-B525-DE1B0EE44237")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ILocation
    {
        void RegisterForReport(IntPtr events, ref Guid reportType, uint requestedReportInterval);
        void UnregisterForReport(ref Guid reportType);
        void GetReport(ref Guid reportType, [MarshalAs(UnmanagedType.Interface)] out object report);
        void GetReportStatus(ref Guid reportType, out int status);
        void GetReportInterval(ref Guid reportType, out uint milliseconds);
        void SetReportInterval(ref Guid reportType, uint milliseconds);
        void GetDesiredAccuracy(ref Guid reportType, out int desiredAccuracy);
        void SetDesiredAccuracy(ref Guid reportType, int desiredAccuracy);
        void RequestPermissions(IntPtr parentWindow, IntPtr reportTypes, uint count, [MarshalAs(UnmanagedType.Bool)] bool modal);
    }

    [ComImport]
    [Guid("7FED806D-0EF8-4F07-80AC-36A0BEAE3134")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ILatLongReport
    {
        void GetSensorId(out Guid sensorId);
        void GetTimestamp(out NativeSystemTime timestamp);
        void GetValue(IntPtr key, IntPtr value);
        void GetLatitude(out double latitude);
        void GetLongitude(out double longitude);
        void GetErrorRadius(out double errorRadius);
        void GetAltitude(out double altitude);
        void GetAltitudeError(out double altitudeError);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSystemTime
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
    }
}
