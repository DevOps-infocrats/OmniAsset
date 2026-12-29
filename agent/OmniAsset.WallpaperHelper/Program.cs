using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Win32;

[assembly: SupportedOSPlatform("windows")]

namespace OmniAsset.WallpaperHelper;

internal static class Program
{
    private const uint SPI_SETDESKWALLPAPER = 0x0014;
    private const uint SPIF_UPDATEINIFILE = 0x01;
    private const uint SPIF_SENDWININICHANGE = 0x02;

    private const string DesktopKeyPath = @"Control Panel\Desktop";
    private const string PolicySystemKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string PolicyActiveDesktopKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static int Main(string[] args)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userDir = Path.Combine(localAppData, "OmniAsset");
        Directory.CreateDirectory(userDir);

        if (args.Any(a => a.Equals("--read-location", StringComparison.OrdinalIgnoreCase)))
        {
            return HandleReadLocationAsync(userDir).GetAwaiter().GetResult();
        }

        if (args.Any(a => a.Equals("--inactivity-lock", StringComparison.OrdinalIgnoreCase)))
        {
            return HandleInactivityLockOverlay(args);
        }

        var logPath = Path.Combine(userDir, "wallpaper-helper.log");
        var resultPath = Path.Combine(userDir, "wallpaper-result.json");
        var sessionId = Process.GetCurrentProcess().SessionId;

        try
        {
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var activeStatePath = Path.Combine(programData, "OmniAsset", "Wallpapers", "active-wallpaper.json");

            if (!File.Exists(activeStatePath))
            {
                Log(logPath, "No active-wallpaper.json found; exiting.");
                return 0;
            }

            var state = JsonSerializer.Deserialize<ActiveWallpaperState>(File.ReadAllText(activeStatePath), JsonOpts);
            if (state == null)
            {
                Log(logPath, "active-wallpaper.json deserialized to null; exiting.");
                return 0;
            }

            if (HasGpoWallpaperLock(out var conflictReason))
            {
                Log(logPath, $"GPO_CONFLICT: {conflictReason}");
                WriteResult(resultPath, new WallpaperHelperResult(state.VersionHash, sessionId, "ConflictDetected", 0, true, conflictReason));
                return 20;
            }

            var baselinePath = Path.Combine(userDir, "user-wallpaper-baseline.json");

            if (state.ResetDesktop)
            {
                RestoreUserBaseline(baselinePath, logPath);
                Log(logPath, $"Reset desktop wallpaper for session {sessionId}.");
                WriteResult(resultPath, new WallpaperHelperResult(state.VersionHash, sessionId, "Reset", 0, false, "Restored user baseline."));
                return 0;
            }

            if (string.IsNullOrWhiteSpace(state.DesktopImagePath) || !File.Exists(state.DesktopImagePath))
            {
                var msg = $"Wallpaper image file not found: '{state.DesktopImagePath}'.";
                Log(logPath, msg);
                WriteResult(resultPath, new WallpaperHelperResult(state.VersionHash, sessionId, "Failed", 2, false, msg));
                return 2;
            }

            var fullImagePath = Path.GetFullPath(state.DesktopImagePath);
            CaptureUserBaselineOnce(userDir, baselinePath);
            EnsurePictureBackgroundMode(logPath);

            var (styleCode, tileCode) = MapWallpaperStyle(state.WallpaperStyle);
            using (var desktopKey = Registry.CurrentUser.CreateSubKey(DesktopKeyPath, writable: true))
            {
                desktopKey?.SetValue("WallpaperStyle", styleCode, RegistryValueKind.String);
                desktopKey?.SetValue("TileWallpaper", tileCode, RegistryValueKind.String);
                desktopKey?.SetValue("WallPaper", fullImagePath, RegistryValueKind.String);
            }

            var spiOk = SystemParametersInfoW(SPI_SETDESKWALLPAPER, 0, fullImagePath, SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE);
            var win32Err = spiOk ? 0 : Marshal.GetLastWin32Error();

            // Always try COM IDesktopWallpaper if SPI failed, or as a repaint guarantee on Win10/11
            var comOk = TrySetViaDesktopWallpaperCom(fullImagePath, logPath);

            if (!spiOk && !comOk)
            {
                var msg = $"SystemParametersInfoW failed (Win32 {win32Err}) and IDesktopWallpaper fallback failed.";
                Log(logPath, msg);
                WriteResult(resultPath, new WallpaperHelperResult(state.VersionHash, sessionId, "Failed", win32Err, false, msg));
                return 3;
            }

            // Best-effort interactive user Lock Screen application (for Pro/Home editions)
            string? lockStatus = null;
            string? lockMessage = null;
            if (state.ApplyLockScreenInUserSession && !state.ResetLockScreen && !string.IsNullOrWhiteSpace(state.LockScreenImagePath))
            {
                (lockStatus, lockMessage) = ApplyLockScreenBestEffortAsync(state.LockScreenImagePath, logPath).GetAwaiter().GetResult();
            }

            Log(logPath, $"Applied '{fullImagePath}' (SPI={spiOk}, COM={comOk}, LockScreen={lockStatus ?? "None"}, version={state.VersionHash}) in session {sessionId}.");
            WriteResult(resultPath, new WallpaperHelperResult(state.VersionHash, sessionId, "Applied", 0, false, "Applied successfully.", lockStatus, lockMessage));
            return 0;
        }
        catch (Exception ex)
        {
            var msg = $"WallpaperHelper error: {ex.Message}";
            Log(logPath, msg);
            WriteResult(resultPath, new WallpaperHelperResult(null, sessionId, "Failed", -1, false, msg));
            return 1;
        }
    }

    private static bool TrySetViaDesktopWallpaperCom(string fullImagePath, string logPath)
    {
        try
        {
            var clsid = new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD");
            var type = Type.GetTypeFromCLSID(clsid);
            if (type == null) return false;

            var instance = Activator.CreateInstance(type);
            if (instance is IDesktopWallpaper desktopWallpaper)
            {
                try
                {
                    desktopWallpaper.SetWallpaper(null, fullImagePath);
                    return true;
                }
                finally
                {
                    Marshal.FinalReleaseComObject(desktopWallpaper);
                }
            }
            return false;
        }
        catch (Exception ex)
        {
            Log(logPath, $"IDesktopWallpaper COM fallback note: {ex.Message}");
            return false;
        }
    }

    private static bool HasGpoWallpaperLock(out string reason)
    {
        using var sysPolicy = Registry.CurrentUser.OpenSubKey(PolicySystemKeyPath, writable: false);
        var gpoWallpaper = sysPolicy?.GetValue("Wallpaper")?.ToString();
        if (!string.IsNullOrWhiteSpace(gpoWallpaper))
        {
            reason = $"HKCU\\{PolicySystemKeyPath}\\Wallpaper is enforced by Group Policy.";
            return true;
        }

        using var adPolicy = Registry.CurrentUser.OpenSubKey(PolicyActiveDesktopKeyPath, writable: false);
        if (adPolicy?.GetValue("NoChangingWallPaper") is int noChange && noChange == 1)
        {
            reason = $"HKCU\\{PolicyActiveDesktopKeyPath}\\NoChangingWallPaper=1 is enforced by Group Policy.";
            return true;
        }

        reason = string.Empty;
        return false;
    }

    private static void CaptureUserBaselineOnce(string userDir, string baselinePath)
    {
        if (File.Exists(baselinePath))
            return;

        Directory.CreateDirectory(userDir);
        using var desktopKey = Registry.CurrentUser.OpenSubKey(DesktopKeyPath, writable: false);
        var baseline = new UserWallpaperBaseline(
            WallpaperPath: desktopKey?.GetValue("Wallpaper")?.ToString() ?? string.Empty,
            WallpaperStyle: desktopKey?.GetValue("WallpaperStyle")?.ToString() ?? "10",
            TileWallpaper: desktopKey?.GetValue("TileWallpaper")?.ToString() ?? "0"
        );
        File.WriteAllText(baselinePath, JsonSerializer.Serialize(baseline, JsonOpts));
    }

    private static void EnsurePictureBackgroundMode(string logPath)
    {
        try
        {
            // Switch Windows 10/11 BackgroundType from Spotlight/Slideshow to Picture (0)
            using (var wpKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers", writable: true))
            {
                wpKey?.SetValue("BackgroundType", 0, RegistryValueKind.DWord);
            }

            using (var spotlightKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\DesktopSpotlight\Settings", writable: true))
            {
                if (spotlightKey != null)
                {
                    spotlightKey.SetValue("EnabledState", 0, RegistryValueKind.DWord);
                }
            }
        }
        catch (Exception ex)
        {
            Log(logPath, $"EnsurePictureBackgroundMode note: {ex.Message}");
        }
    }

    private static void RestoreUserBaseline(string baselinePath, string logPath)
    {
        if (!File.Exists(baselinePath))
            return;

        var baseline = JsonSerializer.Deserialize<UserWallpaperBaseline>(File.ReadAllText(baselinePath), JsonOpts);
        if (baseline == null)
            return;

        using var desktopKey = Registry.CurrentUser.CreateSubKey(DesktopKeyPath, writable: true);
        desktopKey?.SetValue("WallpaperStyle", baseline.WallpaperStyle, RegistryValueKind.String);
        desktopKey?.SetValue("TileWallpaper", baseline.TileWallpaper, RegistryValueKind.String);

        if (!SystemParametersInfoW(SPI_SETDESKWALLPAPER, 0, baseline.WallpaperPath, SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE))
        {
            _ = TrySetViaDesktopWallpaperCom(baseline.WallpaperPath, logPath);
        }
    }

    private static (string WallpaperStyle, string TileWallpaper) MapWallpaperStyle(int style) => style switch
    {
        2 => ("6", "0"),  // Fit
        3 => ("2", "0"),  // Stretch
        4 => ("0", "0"),  // Center
        5 => ("22", "0"), // Span
        _ => ("10", "0")  // Fill (default)
    };

    private static void Log(string logPath, string message)
    {
        try
        {
            File.AppendAllText(logPath, $"[{DateTime.UtcNow:O}] {message}{Environment.NewLine}");
        }
        catch { /* ignore log errors */ }
    }

    private static void WriteResult(string resultPath, WallpaperHelperResult result)
    {
        try
        {
            var temp = $"{resultPath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(result, JsonOpts));
            File.Move(temp, resultPath, overwrite: true);
        }
        catch { /* ignore result write errors */ }
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

    [ComImport]
    [Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
    }

    private static async Task<(string Status, string Message)> ApplyLockScreenBestEffortAsync(string lockImagePath, string logPath)
    {
        try
        {
            var fullLockPath = Path.GetFullPath(lockImagePath);
            if (!File.Exists(fullLockPath))
            {
                var missingMsg = $"Lock screen image file not found: '{fullLockPath}'.";
                Log(logPath, missingMsg);
                return ("Failed", missingMsg);
            }

            // Detect read-only GPO lock before attempting WinRT change
            using (var persPolicy = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Personalization", writable: false))
            {
                if (persPolicy?.GetValue("NoLockScreen") is int noLock && noLock == 1)
                {
                    const string gpoMsg = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\Personalization\\NoLockScreen=1 is enforced by Group Policy.";
                    Log(logPath, $"LOCKSCREEN_GPO_CONFLICT: {gpoMsg}");
                    return ("ConflictDetected", gpoMsg);
                }

                var lockedImg = persPolicy?.GetValue("LockScreenImage")?.ToString();
                if (!string.IsNullOrWhiteSpace(lockedImg))
                {
                    const string gpoMsg = "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\Personalization\\LockScreenImage is enforced by Group Policy.";
                    Log(logPath, $"LOCKSCREEN_GPO_CONFLICT: {gpoMsg}");
                    return ("ConflictDetected", gpoMsg);
                }
            }

            // Disable Windows Spotlight / rotating lock screen fun facts for the current user
            try
            {
                using var cdmKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", writable: true);
                cdmKey?.SetValue("RotatingLockScreenEnabled", 0, RegistryValueKind.DWord);
                cdmKey?.SetValue("RotatingLockScreenOverlayEnabled", 0, RegistryValueKind.DWord);
            }
            catch (Exception ex)
            {
                Log(logPath, $"ContentDeliveryManager Spotlight disable note: {ex.Message}");
            }

            var storageFile = await Windows.Storage.StorageFile.GetFileFromPathAsync(fullLockPath);
            await Windows.System.UserProfile.LockScreen.SetImageFileAsync(storageFile);
            const string okMsg = "Applied (user-level; policy lock requires Enterprise/Education)";
            Log(logPath, $"Lock screen applied via WinRT LockScreen.SetImageFileAsync: '{fullLockPath}'.");
            return ("Applied", okMsg);
        }
        catch (Exception ex)
        {
            var errMsg = $"0x{ex.HResult:X8}: {ex.Message}";
            Log(logPath, $"Lock screen WinRT fallback unsupported/failed: {errMsg}");
            return ("Unsupported", errMsg);
        }
    }

    private record ActiveWallpaperState(
        string? VersionHash,
        Guid? TemplateId,
        string? DesktopImagePath,
        string? DesktopSha256,
        int WallpaperStyle,
        bool ResetDesktop,
        DateTime UpdatedAtUtc,
        string? LockScreenImagePath = null,
        string? LockScreenSha256 = null,
        bool UseDesktopImageForLockScreen = false,
        bool ResetLockScreen = false,
        bool ApplyLockScreenInUserSession = false
    );

    private record WallpaperHelperResult(
        string? VersionHash,
        int SessionId,
        string Status,
        int Win32Error,
        bool ConflictDetected,
        string Message,
        string? LockScreenStatus = null,
        string? LockScreenMessage = null
    );

    private record UserWallpaperBaseline(
        string WallpaperPath,
        string WallpaperStyle,
        string TileWallpaper
    );

    private record UserLocationResult(
        double? Latitude,
        double? Longitude,
        double? AccuracyMeters,
        string? Source,
        string? Status,
        string? Error,
        DateTime CapturedAtUtc
    );

    private static async Task<int> HandleReadLocationAsync(string userDir)
    {
        var logPath = Path.Combine(userDir, "location-helper.log");
        var resultPath = Path.Combine(userDir, "location-result.json");
        try
        {
            var access = await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync();
            if (access != Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed)
            {
                var statusName = access == Windows.Devices.Geolocation.GeolocationAccessStatus.Denied
                    ? "LocationAccessDenied"
                    : "DisabledInWindowsSettings";
                Log(logPath, $"Geolocator access status: {access} ({statusName}).");
                WriteJsonAtomic(resultPath, new UserLocationResult(null, null, null, null, statusName, $"Windows Location access status: {access}", DateTime.UtcNow));
                return 10;
            }

            var geolocator = new Windows.Devices.Geolocation.Geolocator
            {
                DesiredAccuracy = Windows.Devices.Geolocation.PositionAccuracy.High
            };

            var pos = await geolocator.GetGeopositionAsync(
                maximumAge: TimeSpan.FromMinutes(2),
                timeout: TimeSpan.FromSeconds(18));

            var coord = pos.Coordinate;
            var lat = coord.Point.Position.Latitude;
            var lon = coord.Point.Position.Longitude;
            var acc = coord.Accuracy;
            var source = coord.PositionSource switch
            {
                Windows.Devices.Geolocation.PositionSource.WiFi => "WiFi",
                Windows.Devices.Geolocation.PositionSource.Satellite => "Gps",
                Windows.Devices.Geolocation.PositionSource.Cellular => "Cellular",
                Windows.Devices.Geolocation.PositionSource.IPAddress => "WindowsIp",
                _ => "WindowsLocation"
            };

            Log(logPath, $"Location fix acquired: Source={source}, AccuracyMeters={acc:F1}");
            WriteJsonAtomic(resultPath, new UserLocationResult(lat, lon, acc, source, "Ok", null, DateTime.UtcNow));
            return 0;
        }
        catch (TimeoutException ex)
        {
            Log(logPath, $"Location fix timed out: {ex.Message}");
            WriteJsonAtomic(resultPath, new UserLocationResult(null, null, null, null, "Timeout", ex.Message, DateTime.UtcNow));
            return 11;
        }
        catch (Exception ex)
        {
            var reason = ex.HResult == unchecked((int)0x80070005) ? "LocationAccessDenied" : "NoWifiAdapterOrFix";
            Log(logPath, $"Location read failed ({reason}): {ex.Message}");
            WriteJsonAtomic(resultPath, new UserLocationResult(null, null, null, null, reason, ex.Message, DateTime.UtcNow));
            return 12;
        }
    }

    private static void WriteJsonAtomic<T>(string path, T payload)
    {
        try
        {
            var temp = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(payload, JsonOpts));
            File.Move(temp, path, overwrite: true);
        }
        catch { /* ignore write errors */ }
    }

    [STAThread]
    private static int HandleInactivityLockOverlay(string[] args)
    {
        string GetArg(string flag, string fallback)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return fallback;
        }

        var hostname = GetArg("--hostname", Environment.MachineName);
        var reason = GetArg("--reason", "Device exceeded offline inactivity policy.");

        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

        var form = new System.Windows.Forms.Form
        {
            Text = "OmniAsset Security Lock",
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.None,
            WindowState = System.Windows.Forms.FormWindowState.Maximized,
            TopMost = true,
            BackColor = System.Drawing.Color.FromArgb(15, 23, 42),
            ForeColor = System.Drawing.Color.White,
            ShowInTaskbar = false
        };

        form.FormClosing += (s, e) =>
        {
            if (form.Tag?.ToString() != "UNLOCKED")
                e.Cancel = true;
        };

        var panel = new System.Windows.Forms.Panel
        {
            Width = 520,
            Height = 320,
            BackColor = System.Drawing.Color.FromArgb(30, 41, 59)
        };

        var title = new System.Windows.Forms.Label
        {
            Text = $"Device Locked — {hostname}",
            Font = new System.Drawing.Font("Segoe UI", 16, System.Drawing.FontStyle.Bold),
            ForeColor = System.Drawing.Color.White,
            AutoSize = false,
            Width = 460,
            Height = 36,
            Left = 30,
            Top = 28
        };

        var reasonLbl = new System.Windows.Forms.Label
        {
            Text = reason + "\r\nContact your IT administrator for an offline unlock key.",
            Font = new System.Drawing.Font("Segoe UI", 10),
            ForeColor = System.Drawing.Color.FromArgb(203, 213, 225),
            AutoSize = false,
            Width = 460,
            Height = 60,
            Left = 30,
            Top = 74
        };

        var keyBox = new System.Windows.Forms.TextBox
        {
            PlaceholderText = "XXXX-XXXX-XXXX-XXXX",
            Font = new System.Drawing.Font("Consolas", 14, System.Drawing.FontStyle.Bold),
            Width = 460,
            Left = 30,
            Top = 150
        };

        var errLbl = new System.Windows.Forms.Label
        {
            Text = "",
            Font = new System.Drawing.Font("Segoe UI", 9.5f),
            ForeColor = System.Drawing.Color.FromArgb(248, 113, 113),
            AutoSize = false,
            Width = 460,
            Height = 26,
            Left = 30,
            Top = 194
        };

        var unlockBtn = new System.Windows.Forms.Button
        {
            Text = "Unlock Device",
            Font = new System.Drawing.Font("Segoe UI", 10.5f, System.Drawing.FontStyle.Bold),
            BackColor = System.Drawing.Color.FromArgb(79, 70, 229),
            ForeColor = System.Drawing.Color.White,
            FlatStyle = System.Windows.Forms.FlatStyle.Flat,
            Width = 180,
            Height = 40,
            Left = 30,
            Top = 236
        };

        unlockBtn.Click += (_, _) =>
        {
            var key = keyBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                errLbl.Text = "Please enter an offline unlock key.";
                return;
            }

            try
            {
                using var client = new System.IO.Pipes.NamedPipeClientStream(".", "OmniAssetInactivityLockPipe", System.IO.Pipes.PipeDirection.InOut);
                client.Connect(3000);
                using var writer = new StreamWriter(client, System.Text.Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
                using var reader = new StreamReader(client, System.Text.Encoding.UTF8, leaveOpen: true);
                writer.WriteLine(key);
                var resp = reader.ReadLine();
                if (string.Equals(resp, "OK", StringComparison.OrdinalIgnoreCase))
                {
                    form.Tag = "UNLOCKED";
                    form.Close();
                }
                else
                {
                    errLbl.Text = "Invalid or already-used unlock key.";
                }
            }
            catch (Exception ex)
            {
                errLbl.Text = $"Unable to verify key with OmniAssetAgent service: {ex.Message}";
            }
        };

        panel.Controls.AddRange([title, reasonLbl, keyBox, errLbl, unlockBtn]);
        form.Controls.Add(panel);
        form.Load += (_, _) =>
        {
            panel.Left = (form.ClientSize.Width - panel.Width) / 2;
            panel.Top = (form.ClientSize.Height - panel.Height) / 2;
        };
        form.Resize += (_, _) =>
        {
            panel.Left = (form.ClientSize.Width - panel.Width) / 2;
            panel.Top = (form.ClientSize.Height - panel.Height) / 2;
        };

        System.Windows.Forms.Application.Run(form);
        return 0;
    }
}
