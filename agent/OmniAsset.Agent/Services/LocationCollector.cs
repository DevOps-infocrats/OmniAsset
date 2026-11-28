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

    public LocationCollector(HttpClient httpClient, ILogger<LocationCollector> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public void Dispose() => _httpClient.Dispose();

    public async Task<LocationSample?> GetLocationSampleAsync(
        bool allowIpGeolocationFallback,
        CancellationToken cancellationToken = default)
    {
        var windowsLocation = TryGetWindowsLocation();
        if (windowsLocation != null || !allowIpGeolocationFallback)
            return windowsLocation;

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
                _logger.LogWarning("IP geolocation provider returned no valid coordinates.");
                return null;
            }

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
            _logger.LogWarning(ex, "IP geolocation fallback request failed.");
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

    private LocationSample? TryGetWindowsLocation()
    {
        if (!OperatingSystem.IsWindows())
            return null;

        object? reportObject = null;
        ILocation? location = null;

        try
        {
            location = (ILocation)new NativeLocation();
            var reportType = LatitudeLongitudeReportId;
            location.GetReport(ref reportType, out reportObject);

            if (reportObject is not ILatLongReport report)
                return null;

            report.GetLatitude(out var latitude);
            report.GetLongitude(out var longitude);
            report.GetErrorRadius(out var accuracyMeters);

            if (!double.IsFinite(latitude) ||
                !double.IsFinite(longitude) ||
                latitude is < -90 or > 90 ||
                longitude is < -180 or > 180)
            {
                _logger.LogWarning("Windows Location API returned invalid coordinates.");
                return null;
            }

            report.GetTimestamp(out var timestamp);
            var timestampUtc = DateTime.UtcNow;
            try
            {
                if (timestamp.Year >= 1601)
                {
                    timestampUtc = new DateTime(
                        timestamp.Year,
                        timestamp.Month,
                        timestamp.Day,
                        timestamp.Hour,
                        timestamp.Minute,
                        timestamp.Second,
                        timestamp.Milliseconds,
                        DateTimeKind.Utc);
                }
            }
            catch (ArgumentOutOfRangeException ex)
            {
                _logger.LogDebug(ex, "Windows Location API returned an invalid sample timestamp; using the collection time.");
            }

            return new LocationSample(
                TimestampUtc: timestampUtc,
                Latitude: latitude,
                Longitude: longitude,
                AccuracyMeters: double.IsFinite(accuracyMeters) && accuracyMeters >= 0 ? accuracyMeters : null,
                Provider: 1
            );
        }
        catch (COMException ex)
        {
            _logger.LogDebug(ex, "Windows Location API is unavailable or permission is not granted; trying the configured fallback.");
        }
        catch (InvalidCastException ex)
        {
            _logger.LogDebug(ex, "Windows Location API did not provide a latitude/longitude report.");
        }
        finally
        {
            if (reportObject != null && Marshal.IsComObject(reportObject))
                Marshal.FinalReleaseComObject(reportObject);
            if (location != null && Marshal.IsComObject(location))
                Marshal.FinalReleaseComObject(location);
        }

        return null;
    }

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
    private class NativeLocation
    {
    }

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
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }
}
