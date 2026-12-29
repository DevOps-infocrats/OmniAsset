using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;

namespace OmniAsset.Agent.Services;

public record HelperDispatchResult(
    bool Dispatched,
    bool Succeeded,
    bool ConflictDetected,
    int ExitCode,
    string Message,
    string? LockScreenStatus = null,
    string? LockScreenMessage = null
);

public record UserLocationResult(
    double? Latitude,
    double? Longitude,
    double? AccuracyMeters,
    string? Source,
    string? Status,
    string? Error,
    DateTime CapturedAtUtc
);

[SupportedOSPlatform("windows")]
public static class SessionLauncher
{
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    private const uint CREATE_NO_WINDOW = 0x08000000;
    private const uint TOKEN_ALL_ACCESS = 0xF01FF;
    private const uint WAIT_OBJECT_0 = 0x00000000;

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static HelperDispatchResult LaunchHelperInActiveSessions(string helperPath, string expectedVersionHash, ILogger logger)
    {
        if (!File.Exists(helperPath))
        {
            return new HelperDispatchResult(false, false, false, -1,
                "Wallpaper helper (OmniAsset.WallpaperHelper.exe) not installed; re-install using Windows Agent .zip.");
        }

        if (Environment.UserInteractive)
        {
            return RunInteractiveDirect(helperPath, expectedVersionHash);
        }

        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var pSessionInfo, out var sessionCount))
        {
            var err = Marshal.GetLastWin32Error();
            return new HelperDispatchResult(false, false, false, err, $"WTSEnumerateSessions failed with Win32 error {err}.");
        }

            int launched = 0;
            bool anyConflict = false;
            var failures = new List<string>();
            string? lockStatus = null;
            string? lockMessage = null;

            try
            {
                var structSize = Marshal.SizeOf<WTS_SESSION_INFO>();
                for (int i = 0; i < sessionCount; i++)
                {
                    var info = Marshal.PtrToStructure<WTS_SESSION_INFO>(pSessionInfo + i * structSize);
                    if (info.State != WTS_CONNECTSTATE_CLASS.WTSActive || info.SessionId <= 0)
                        continue;

                    var sessionResult = LaunchInSession(info.SessionId, helperPath, expectedVersionHash, logger);
                    launched++;
                    if (sessionResult.ConflictDetected)
                        anyConflict = true;
                    if (!sessionResult.Succeeded)
                        failures.Add($"Session {info.SessionId}: {sessionResult.Message}");
                    if (!string.IsNullOrWhiteSpace(sessionResult.LockScreenStatus))
                    {
                        lockStatus = sessionResult.LockScreenStatus;
                        lockMessage = sessionResult.LockScreenMessage;
                    }
                }
            }
            finally
            {
                WTSFreeMemory(pSessionInfo);
            }

            if (launched == 0)
            {
                // No interactive user logged in right now; Scheduled Task AtLogOn will apply on next login
                return new HelperDispatchResult(false, true, false, 0,
                    "No active interactive user session; wallpaper queued for next user logon.");
            }

            if (anyConflict)
            {
                return new HelperDispatchResult(true, false, true, 20, string.Join(" | ", failures), lockStatus, lockMessage);
            }

            if (failures.Count > 0)
            {
                return new HelperDispatchResult(true, false, false, 1, string.Join(" | ", failures), lockStatus, lockMessage);
            }

            return new HelperDispatchResult(true, true, false, 0, $"Applied across {launched} active session(s).", lockStatus, lockMessage);
    }

    public static void LaunchInactivityLockOverlayInActiveSessions(string helperPath, string hostname, string reason, ILogger logger)
    {
        if (!File.Exists(helperPath))
            return;

        if (Process.GetProcessesByName("OmniAsset.WallpaperHelper").Any())
            return;

        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var pSessionInfo, out var sessionCount))
            return;

        try
        {
            var structSize = Marshal.SizeOf<WTS_SESSION_INFO>();
            for (int i = 0; i < sessionCount; i++)
            {
                var info = Marshal.PtrToStructure<WTS_SESSION_INFO>(pSessionInfo + i * structSize);
                if (info.State != WTS_CONNECTSTATE_CLASS.WTSActive || info.SessionId <= 0)
                    continue;

                if (!WTSQueryUserToken((uint)info.SessionId, out var userToken))
                    continue;

                IntPtr primaryToken = IntPtr.Zero;
                IntPtr envBlock = IntPtr.Zero;
                PROCESS_INFORMATION pi = default;
                try
                {
                    if (!DuplicateTokenEx(userToken, TOKEN_ALL_ACCESS, IntPtr.Zero,
                        SECURITY_IMPERSONATION_LEVEL.SecurityImpersonation, TOKEN_TYPE.TokenPrimary, out primaryToken))
                        continue;

                    if (!CreateEnvironmentBlock(out envBlock, primaryToken, false))
                        continue;

                    var safeReason = reason.Replace("\"", "'");
                    var safeHost = hostname.Replace("\"", "'");
                    var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = @"winsta0\default" };
                    var cmdLine = $"\"{helperPath}\" --inactivity-lock --hostname \"{safeHost}\" --reason \"{safeReason}\"";
                    if (!CreateProcessAsUser(primaryToken, helperPath, cmdLine, IntPtr.Zero, IntPtr.Zero, false,
                        CREATE_NO_WINDOW | CREATE_UNICODE_ENVIRONMENT, envBlock,
                        Path.GetDirectoryName(helperPath) ?? AppContext.BaseDirectory, ref si, out pi))
                    {
                        logger.LogWarning("CreateProcessAsUser(--inactivity-lock) failed for session {SessionId} (Win32 {Err}).", info.SessionId, Marshal.GetLastWin32Error());
                    }
                }
                finally
                {
                    if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
                    if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
                    if (envBlock != IntPtr.Zero) DestroyEnvironmentBlock(envBlock);
                    if (primaryToken != IntPtr.Zero) CloseHandle(primaryToken);
                    CloseHandle(userToken);
                }
            }
        }
        finally
        {
            WTSFreeMemory(pSessionInfo);
        }
    }

    public static UserLocationResult? LaunchLocationReadInActiveSession(string helperPath, ILogger logger)
    {
        if (!File.Exists(helperPath))
            return null;

        if (Environment.UserInteractive)
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = helperPath,
                ArgumentList = { "--read-location" },
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc != null && proc.WaitForExit(24000))
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var resultFile = Path.Combine(localAppData, "OmniAsset", "location-result.json");
                if (File.Exists(resultFile))
                    return JsonSerializer.Deserialize<UserLocationResult>(File.ReadAllText(resultFile), JsonOpts);
            }
            return null;
        }

        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out var pSessionInfo, out var sessionCount))
            return null;

        try
        {
            var structSize = Marshal.SizeOf<WTS_SESSION_INFO>();
            for (int i = 0; i < sessionCount; i++)
            {
                var info = Marshal.PtrToStructure<WTS_SESSION_INFO>(pSessionInfo + i * structSize);
                if (info.State != WTS_CONNECTSTATE_CLASS.WTSActive || info.SessionId <= 0)
                    continue;

                if (!WTSQueryUserToken((uint)info.SessionId, out var userToken))
                    continue;

                IntPtr primaryToken = IntPtr.Zero;
                IntPtr envBlock = IntPtr.Zero;
                PROCESS_INFORMATION pi = default;
                try
                {
                    if (!DuplicateTokenEx(userToken, TOKEN_ALL_ACCESS, IntPtr.Zero,
                        SECURITY_IMPERSONATION_LEVEL.SecurityImpersonation, TOKEN_TYPE.TokenPrimary, out primaryToken))
                        continue;

                    if (!CreateEnvironmentBlock(out envBlock, primaryToken, false))
                        continue;

                    var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = @"winsta0\default" };
                    var cmdLine = $"\"{helperPath}\" --read-location";
                    if (!CreateProcessAsUser(primaryToken, helperPath, cmdLine, IntPtr.Zero, IntPtr.Zero, false,
                        CREATE_NO_WINDOW | CREATE_UNICODE_ENVIRONMENT, envBlock,
                        Path.GetDirectoryName(helperPath) ?? AppContext.BaseDirectory, ref si, out pi))
                    {
                        logger.LogDebug("CreateProcessAsUser(--read-location) failed for session {SessionId} (Win32 {Err}).", info.SessionId, Marshal.GetLastWin32Error());
                        continue;
                    }

                    if (WaitForSingleObject(pi.hProcess, 24000) != WAIT_OBJECT_0)
                        continue;

                    var profileDir = GetUserProfileDirectoryPath(primaryToken);
                    if (string.IsNullOrWhiteSpace(profileDir))
                        continue;

                    var resultPath = Path.Combine(profileDir, "AppData", "Local", "OmniAsset", "location-result.json");
                    if (File.Exists(resultPath))
                    {
                        var parsed = JsonSerializer.Deserialize<UserLocationResult>(File.ReadAllText(resultPath), JsonOpts);
                        if (parsed != null)
                            return parsed;
                    }
                }
                finally
                {
                    if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
                    if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
                    if (envBlock != IntPtr.Zero) DestroyEnvironmentBlock(envBlock);
                    if (primaryToken != IntPtr.Zero) CloseHandle(primaryToken);
                    CloseHandle(userToken);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Interactive session location read failed.");
        }
        finally
        {
            WTSFreeMemory(pSessionInfo);
        }

        return null;
    }

    private static string? GetUserProfileDirectoryPath(IntPtr primaryToken)
    {
        uint size = 260;
        var sb = new StringBuilder((int)size);
        return GetUserProfileDirectoryW(primaryToken, sb, ref size) ? sb.ToString() : null;
    }

    private static HelperDispatchResult RunInteractiveDirect(string helperPath, string expectedVersionHash)
    {
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = helperPath,
            ArgumentList = { "--apply-current-user" },
            UseShellExecute = false,
            CreateNoWindow = true
        });

        if (proc == null)
            return new HelperDispatchResult(false, false, false, -1, "Failed to start OmniAsset.WallpaperHelper.exe.");

        if (!proc.WaitForExit(15000))
            return new HelperDispatchResult(true, false, false, -2, "Wallpaper helper timed out.");

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var resultPath = Path.Combine(localAppData, "OmniAsset", "wallpaper-result.json");
        return EvaluateOutcome(proc.ExitCode, expectedVersionHash, resultPath);
    }

    private static HelperDispatchResult LaunchInSession(int sessionId, string helperPath, string expectedVersionHash, ILogger logger)
    {
        if (!WTSQueryUserToken((uint)sessionId, out var userToken))
        {
            var err = Marshal.GetLastWin32Error();
            logger.LogWarning("WTSQueryUserToken failed for session {SessionId} (Win32 error {Error}).", sessionId, err);
            return new HelperDispatchResult(false, false, false, err, $"WTSQueryUserToken failed (Win32 {err}).");
        }

        IntPtr primaryToken = IntPtr.Zero;
        IntPtr envBlock = IntPtr.Zero;
        PROCESS_INFORMATION pi = default;

        try
        {
            if (!DuplicateTokenEx(
                    userToken,
                    TOKEN_ALL_ACCESS,
                    IntPtr.Zero,
                    SECURITY_IMPERSONATION_LEVEL.SecurityImpersonation,
                    TOKEN_TYPE.TokenPrimary,
                    out primaryToken))
            {
                var err = Marshal.GetLastWin32Error();
                logger.LogWarning("DuplicateTokenEx failed for session {SessionId} (Win32 error {Error}).", sessionId, err);
                return new HelperDispatchResult(false, false, false, err, $"DuplicateTokenEx failed (Win32 {err}).");
            }

            if (!CreateEnvironmentBlock(out envBlock, primaryToken, false))
            {
                var err = Marshal.GetLastWin32Error();
                logger.LogWarning("CreateEnvironmentBlock failed for session {SessionId} (Win32 error {Error}).", sessionId, err);
                return new HelperDispatchResult(false, false, false, err, $"CreateEnvironmentBlock failed (Win32 {err}).");
            }

            var si = new STARTUPINFO
            {
                cb = Marshal.SizeOf<STARTUPINFO>(),
                lpDesktop = @"winsta0\default"
            };

            var cmdLine = $"\"{helperPath}\" --apply-current-user";
            var creationFlags = CREATE_NO_WINDOW | CREATE_UNICODE_ENVIRONMENT;

            if (!CreateProcessAsUser(
                    primaryToken,
                    helperPath,
                    cmdLine,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    creationFlags,
                    envBlock,
                    Path.GetDirectoryName(helperPath) ?? AppContext.BaseDirectory,
                    ref si,
                    out pi))
            {
                var err = Marshal.GetLastWin32Error();
                var msg = new Win32Exception(err).Message;
                logger.LogWarning("CreateProcessAsUser failed for session {SessionId} (Win32 {Error}: {Msg}).", sessionId, err, msg);
                return new HelperDispatchResult(false, false, false, err, $"CreateProcessAsUser failed (Win32 {err}: {msg}).");
            }

            var waitResult = WaitForSingleObject(pi.hProcess, 15000);
            if (waitResult != WAIT_OBJECT_0)
            {
                return new HelperDispatchResult(true, false, false, -2, "Wallpaper helper did not exit within 15s.");
            }

            if (!GetExitCodeProcess(pi.hProcess, out var exitCode))
            {
                var err = Marshal.GetLastWin32Error();
                return new HelperDispatchResult(true, false, false, err, $"GetExitCodeProcess failed (Win32 {err}).");
            }

            var profileDir = GetUserProfileDirectoryPath(primaryToken);
            var resultPath = string.IsNullOrWhiteSpace(profileDir)
                ? null
                : Path.Combine(profileDir, "AppData", "Local", "OmniAsset", "wallpaper-result.json");

            return EvaluateOutcome((int)exitCode, expectedVersionHash, resultPath);
        }
        finally
        {
            if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
            if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
            if (envBlock != IntPtr.Zero) DestroyEnvironmentBlock(envBlock);
            if (primaryToken != IntPtr.Zero) CloseHandle(primaryToken);
            CloseHandle(userToken);
        }
    }

    private static HelperDispatchResult EvaluateOutcome(int exitCode, string expectedVersionHash, string? resultPath)
    {
        WallpaperHelperOutcome? outcome = null;
        if (!string.IsNullOrWhiteSpace(resultPath) && File.Exists(resultPath))
        {
            try
            {
                outcome = JsonSerializer.Deserialize<WallpaperHelperOutcome>(File.ReadAllText(resultPath), JsonOpts);
            }
            catch { /* ignore malformed result */ }
        }

        if (exitCode == 20)
        {
            return new HelperDispatchResult(true, false, true, exitCode,
                outcome?.Message ?? "Group Policy wallpaper lock detected in user session.",
                outcome?.LockScreenStatus, outcome?.LockScreenMessage);
        }

        if (exitCode != 0)
        {
            return new HelperDispatchResult(true, false, false, exitCode,
                outcome?.Message ?? $"Wallpaper helper exited with code {exitCode}.",
                outcome?.LockScreenStatus, outcome?.LockScreenMessage);
        }

        if (outcome != null && !string.IsNullOrWhiteSpace(expectedVersionHash) &&
            !string.Equals(outcome.VersionHash, expectedVersionHash, StringComparison.OrdinalIgnoreCase))
        {
            return new HelperDispatchResult(true, false, false, 0,
                $"Helper result versionHash mismatch (expected {expectedVersionHash}, got {outcome.VersionHash ?? "null"}).",
                outcome.LockScreenStatus, outcome.LockScreenMessage);
        }

        return new HelperDispatchResult(true, true, false, 0,
            $"Applied (version {expectedVersionHash[..Math.Min(8, expectedVersionHash.Length)]}).",
            outcome?.LockScreenStatus, outcome?.LockScreenMessage);
    }

    private sealed record WallpaperHelperOutcome(
        string? VersionHash,
        int SessionId,
        string Status,
        int Win32Error,
        bool ConflictDetected,
        string Message,
        string? LockScreenStatus = null,
        string? LockScreenMessage = null
    );

    private enum WTS_CONNECTSTATE_CLASS { WTSActive = 0 }
    private enum SECURITY_IMPERSONATION_LEVEL { SecurityImpersonation = 2 }
    private enum TOKEN_TYPE { TokenPrimary = 1 }

    [StructLayout(LayoutKind.Sequential)]
    private struct WTS_SESSION_INFO
    {
        public int SessionId;
        public IntPtr pWinStationName;
        public WTS_CONNECTSTATE_CLASS State;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSEnumerateSessions(IntPtr hServer, int Reserved, int Version, out IntPtr ppSessionInfo, out int pCount);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr pMemory);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(uint SessionId, out IntPtr phToken);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(
        IntPtr hExistingToken, uint dwDesiredAccess, IntPtr lpTokenAttributes,
        SECURITY_IMPERSONATION_LEVEL ImpersonationLevel, TOKEN_TYPE TokenType, out IntPtr phNewToken);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(out IntPtr lpEnvironment, IntPtr hToken, bool bInherit);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool DestroyEnvironmentBlock(IntPtr lpEnvironment);

    [DllImport("userenv.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetUserProfileDirectoryW(IntPtr hToken, StringBuilder lpProfileDir, ref uint lpcchSize);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(
        IntPtr hToken, string? lpApplicationName, string lpCommandLine, IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags, IntPtr lpEnvironment,
        string lpCurrentDirectory, ref STARTUPINFO lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}
