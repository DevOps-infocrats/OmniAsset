using System.Diagnostics;
using System.Reflection;
using System.Net.Http.Json;
using System.Security.Principal;
using OmniAsset.Agent;
using OmniAsset.Agent.Models;
using OmniAsset.Agent.Services;

if (args.Length > 0)
{
    var firstArg = args[0].Trim();

    if (firstArg.Equals("--help", StringComparison.OrdinalIgnoreCase) ||
        firstArg.Equals("-h", StringComparison.OrdinalIgnoreCase) ||
        firstArg.Equals("help", StringComparison.OrdinalIgnoreCase) ||
        firstArg.Equals("/?", StringComparison.OrdinalIgnoreCase))
    {
        PrintUsage();
        return 0;
    }

    if (firstArg.Equals("--version", StringComparison.OrdinalIgnoreCase) ||
        firstArg.Equals("-v", StringComparison.OrdinalIgnoreCase) ||
        firstArg.Equals("version", StringComparison.OrdinalIgnoreCase))
    {
        PrintVersion();
        return 0;
    }

    if (firstArg.Equals("status", StringComparison.OrdinalIgnoreCase))
    {
        HandleStatusCommand();
        return 0;
    }

    if (firstArg.Equals("enroll", StringComparison.OrdinalIgnoreCase))
    {
        return await HandleEnrollCommandAsync(args);
    }

    if (firstArg.Equals("auto-enroll", StringComparison.OrdinalIgnoreCase))
    {
        return await HandleAutoEnrollCommandAsync(args);
    }

    if (firstArg.Equals("install", StringComparison.OrdinalIgnoreCase) ||
        firstArg.Equals("--install", StringComparison.OrdinalIgnoreCase))
    {
        return HandleWindowsServiceCommand(install: true);
    }

    if (firstArg.Equals("uninstall", StringComparison.OrdinalIgnoreCase) ||
        firstArg.Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
    {
        return HandleWindowsServiceCommand(install: false);
    }

    // Unrecognized command or option
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"Error: Unrecognized command or option '{args[0]}'.");
    Console.ResetColor();
    Console.WriteLine("Run 'OmniAsset.Agent.exe --help' for available commands and usage.");
    return 1;
}

// Windows Service / Background Worker execution (no CLI arguments passed)
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "OmniAssetAgent";
});

builder.Services.AddSingleton<CredentialVault>();
builder.Services.AddSingleton<InventoryCollector>();
builder.Services.AddSingleton(serviceProvider => new LocationCollector(
    new HttpClient { Timeout = TimeSpan.FromSeconds(15) },
    serviceProvider.GetRequiredService<ILogger<LocationCollector>>()));
builder.Services.AddSingleton<WallpaperPolicyService>();
builder.Services.AddSingleton<InactivityLockAgentService>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
return 0;

static async Task<int> HandleAutoEnrollCommandAsync(string[] args)
{
    var force = args.Any(a => a.Equals("--force", StringComparison.OrdinalIgnoreCase));
    var employeeName = TrimOrNull(GetCliOption(args, "--employee-name"));
    var employeeEmail = NormalizeEmailList(GetCliOption(args, "--employee-email"));
    var employeeId = TrimOrNull(GetCliOption(args, "--employee-id"));
    var department = TrimOrNull(GetCliOption(args, "--department"));
    var officeLocation = TrimOrNull(GetCliOption(args, "--office-location"));
    var assetTag = TrimOrNull(GetCliOption(args, "--asset-tag"));
    var notes = TrimOrNull(GetCliOption(args, "--notes"));

    Console.WriteLine("=== OmniAsset Zero-Token Auto-Enrollment ===");
    var vault = new CredentialVault();
    if (!force && vault.LoadCredentials() != null)
    {
        Console.WriteLine("Endpoint is already enrolled in DPAPI vault; preserving existing device credentials.");
        return 0;
    }

    var config = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
        .Build();

    var serverUrl = config["ServerUrl"]?.Trim().TrimEnd('/');
    var orgKey = config["OrgEnrollmentKey"]?.Trim();
    var allowInsecureHttp = config.GetValue("AllowInsecureHttpInDev", false);

    if (string.IsNullOrWhiteSpace(serverUrl) || string.IsNullOrWhiteSpace(orgKey))
    {
        Console.Error.WriteLine("Error: appsettings.json is missing 'ServerUrl' or 'OrgEnrollmentKey'.");
        return 1;
    }

    if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out var uri) ||
        (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
         !(allowInsecureHttp && uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))))
    {
        Console.Error.WriteLine($"Error: HTTPS is required for ServerUrl '{serverUrl}' (set AllowInsecureHttpInDev: true for local HTTP dev).");
        return 1;
    }

    try
    {
        var collector = new InventoryCollector();
        var inv = collector.CollectInventory();

        var payload = new AgentAutoEnrollPayload(
            OrgEnrollmentKey: orgKey,
            Hostname: inv.Hostname,
            OperatingSystem: inv.OperatingSystem,
            OsVersion: inv.OsVersion,
            OsBuild: inv.OsBuild,
            Architecture: inv.Architecture,
            CpuName: inv.CpuName,
            CpuCores: inv.CpuCores,
            LogicalProcessors: inv.LogicalProcessors,
            TotalRamBytes: inv.TotalRamBytes,
            DiskCapacityGb: inv.DiskCapacityGb,
            DiskFreeSpaceGb: inv.DiskFreeSpaceGb,
            PrimaryIpAddress: inv.PrimaryIpAddress,
            MacAddress: inv.MacAddress,
            SystemSerialNumber: inv.SystemSerialNumber,
            BiosVersion: inv.BiosVersion,
            AgentVersion: inv.AgentVersion,
            Drives: inv.Drives,
            MemoryModules: inv.MemoryModules,
            EmployeeName: employeeName,
            EmployeeEmail: employeeEmail,
            EmployeeId: employeeId,
            Department: department,
            OfficeLocation: officeLocation,
            AssetTag: assetTag,
            Notes: notes
        );

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var response = await client.PostAsJsonAsync($"{serverUrl}/api/v1/agent/auto-enroll", payload);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync();
            Console.Error.WriteLine($"Auto-enrollment failed (HTTP {response.StatusCode}): {err}");
            return 2;
        }

        var result = await response.Content.ReadFromJsonAsync<AgentAutoEnrollResult>();
        if (result == null)
        {
            Console.Error.WriteLine("Failed to parse auto-enrollment response.");
            return 3;
        }

        vault.SaveCredentials(new AgentCredentials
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
        });

        Console.WriteLine($"SUCCESS: Endpoint auto-enrolled (DeviceId={result.DeviceId}, Status={result.Status}).");
        return 0;
    }
    catch (HttpRequestException ex)
    {
        Console.Error.WriteLine($"Auto-enrollment connection failed ({serverUrl}): {ex.Message}");
        Console.Error.WriteLine("Verify that the OmniAsset API is running, reachable from this PC, and Windows Firewall allows the port.");
        return 99;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Auto-enrollment error ({serverUrl}): {ex.Message}");
        return 99;
    }
}

static void PrintUsage()
{
    Console.WriteLine("=== OmniAsset Windows Endpoint Agent (OmniAsset.Agent) ===");
    Console.WriteLine();
    Console.WriteLine("Usage:");
    Console.WriteLine("  OmniAsset.Agent.exe [command] [options]");
    Console.WriteLine("  OmniAsset.Agent.exe                             Run as Windows Service / background telemetry worker");
    Console.WriteLine();
    Console.WriteLine("Commands:");
    Console.WriteLine("  enroll --server <URL> --token <TOKEN>           Enroll and bind this endpoint to an authorized tenant");
    Console.WriteLine("  install                                         Install and start the Windows service (run as Administrator)");
    Console.WriteLine("  uninstall                                       Stop and remove the Windows service (run as Administrator)");
    Console.WriteLine("  status                                          Display current local enrollment and device status");
    Console.WriteLine("  --version, -v                                   Display agent application version");
    Console.WriteLine("  --help, -h, /?                                  Display this help documentation");
    Console.WriteLine();
    Console.WriteLine("Enrollment Options:");
    Console.WriteLine("  --server <URL>    Base URL of the OmniAsset server (e.g. https://itam.example.com)");
    Console.WriteLine("  --token  <TOKEN>  Single-use enrollment invitation token issued by the tenant administrator");
    Console.WriteLine();
    Console.WriteLine("Examples:");
    Console.WriteLine("  OmniAsset.Agent.exe enroll --server https://itam.example.com --token ABC123XYZ");
    Console.WriteLine("  OmniAsset.Agent.exe install");
    Console.WriteLine("  OmniAsset.Agent.exe uninstall");
    Console.WriteLine("  OmniAsset.Agent.exe status");
    Console.WriteLine("  OmniAsset.Agent.exe --version");
}

static void PrintVersion()
{
    var version = typeof(Worker).Assembly.GetName().Version?.ToString(3) ?? "1.1.0";
    Console.WriteLine($"OmniAsset.Agent version {version}");
}

static async Task<int> HandleEnrollCommandAsync(string[] args)
{
    Console.WriteLine("=== OmniAsset Agent Enrollment ===");

    string? serverUrl = null;
    string? token = null;

    for (int i = 0; i < args.Length; i++)
    {
        if (args[i].Equals("--server", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            serverUrl = args[i + 1];
        else if (args[i].Equals("--token", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            token = args[i + 1];
    }

    if (string.IsNullOrWhiteSpace(serverUrl) || string.IsNullOrWhiteSpace(token))
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("Error: Missing required parameters '--server' or '--token'.");
        Console.ResetColor();
        Console.WriteLine("Usage: OmniAsset.Agent.exe enroll --server <SERVER_URL> --token <ENROLLMENT_TOKEN>");
        return 1;
    }

    try
    {
        Console.WriteLine($"Connecting to {serverUrl.TrimEnd('/')} with enrollment token...");
        var collector = new InventoryCollector();
        var inv = collector.CollectInventory();

        Console.WriteLine($"Gathered hardware inventory: {inv.CpuName}, {inv.TotalRamGb} GB RAM, Hostname: {inv.Hostname}");

        var payload = new AgentEnrollmentPayload(
            EnrollmentToken: token.Trim(),
            Hostname: inv.Hostname,
            OperatingSystem: inv.OperatingSystem,
            OsVersion: inv.OsVersion,
            OsBuild: inv.OsBuild,
            Architecture: inv.Architecture,
            CpuName: inv.CpuName,
            CpuCores: inv.CpuCores,
            LogicalProcessors: inv.LogicalProcessors,
            TotalRamBytes: inv.TotalRamBytes,
            DiskCapacityGb: inv.DiskCapacityGb,
            DiskFreeSpaceGb: inv.DiskFreeSpaceGb,
            Drives: inv.Drives,
            MemoryModules: inv.MemoryModules,
            PrimaryIpAddress: inv.PrimaryIpAddress,
            MacAddress: inv.MacAddress,
            SystemSerialNumber: inv.SystemSerialNumber,
            BiosVersion: inv.BiosVersion,
            AgentVersion: inv.AgentVersion
        );

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var url = $"{serverUrl.TrimEnd('/')}/api/v1/agent/enroll";

        var response = await client.PostAsJsonAsync(url, payload);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"Enrollment failed (HTTP {response.StatusCode}): {err}");
            Console.ResetColor();
            return 2;
        }

        var result = await response.Content.ReadFromJsonAsync<EnrollmentResult>();
        if (result == null)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Failed to parse enrollment server response.");
            Console.ResetColor();
            return 3;
        }

        var vault = new CredentialVault();
        vault.SaveCredentials(new AgentCredentials
        {
            ServerUrl = serverUrl.TrimEnd('/'),
            DeviceId = result.DeviceId,
            TenantId = result.TenantId,
            DeviceSecret = result.DeviceSecret,
            HeartbeatIntervalSeconds = result.HeartbeatIntervalSeconds,
            LocationIntervalMinutes = result.LocationIntervalMinutes,
            LocationReportingEnabled = result.LocationReportingEnabled,
            AllowIpGeolocationFallback = result.AllowIpGeolocationFallback,
            EnrolledAtUtc = DateTime.UtcNow
        });

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("SUCCESS: Endpoint successfully enrolled and securely bound to tenant!");
        Console.WriteLine($"Device ID:          {result.DeviceId}");
        Console.WriteLine($"Tenant ID:          {result.TenantId}");
        Console.WriteLine($"Heartbeat Interval: {result.HeartbeatIntervalSeconds}s");
        Console.WriteLine("Device credentials locked in Windows DPAPI storage.");
        Console.ResetColor();
        return 0;
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"Enrollment error: {ex.Message}");
        Console.ResetColor();
        return 99;
    }
}

static int HandleWindowsServiceCommand(bool install)
{
    const string serviceName = "OmniAssetAgent";

    if (!OperatingSystem.IsWindows())
    {
        Console.Error.WriteLine("Windows service commands are available only on Windows.");
        return 1;
    }

    using var identity = WindowsIdentity.GetCurrent();
    var principal = new WindowsPrincipal(identity);
    if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
    {
        Console.Error.WriteLine("Run this command from an elevated Administrator terminal.");
        return 1;
    }

    if (install)
    {
        if (new CredentialVault().LoadCredentials() == null)
        {
            Console.Error.WriteLine("Enroll this endpoint before installing the service.");
            return 1;
        }

        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath) ||
            !Path.GetFileNameWithoutExtension(executablePath).Equals("OmniAsset.Agent", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Run install from the published OmniAsset.Agent.exe, not from dotnet run.");
            return 1;
        }

        var createResult = RunServiceControl(
            "create",
            serviceName,
            "binPath=",
            executablePath,
            "start=",
            "auto",
            "obj=",
            "LocalSystem",
            "DisplayName=",
            "OmniAsset Endpoint Agent");
        if (createResult.ExitCode != 0)
        {
            Console.Error.WriteLine($"Service installation failed: {createResult.Output}");
            return createResult.ExitCode;
        }

        _ = RunServiceControl("description", serviceName, "Enterprise IT asset inventory, telemetry, and device policy enforcement service.");
        _ = RunServiceControl("failure", serviceName, "reset=", "86400", "actions=", "restart/60000/restart/60000/restart/60000");
        // Standard Users: query status/config only (no stop/modify/delete); SYSTEM & Administrators: full control
        _ = RunServiceControl("sdset", serviceName, "D:(A;;CCLCSWRPLORC;;;AU)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)");

        var startResult = RunServiceControl("start", serviceName);
        if (startResult.ExitCode != 0)
        {
            Console.Error.WriteLine($"Service was installed but could not be started: {startResult.Output}");
            return startResult.ExitCode;
        }

        // Register WallpaperHelper logon task when OmniAsset.WallpaperHelper.exe is present beside the agent
        var helperExe = Path.Combine(Path.GetDirectoryName(executablePath)!, "OmniAsset.WallpaperHelper.exe");
        if (File.Exists(helperExe))
        {
            RegisterWallpaperHelperScheduledTask(helperExe);
        }
        else
        {
            Console.WriteLine("Note: OmniAsset.WallpaperHelper.exe not found beside agent; Desktop Wallpaper policy requires the .zip package.");
        }

        Console.WriteLine("OmniAsset Agent service installed and started.");
        return 0;
    }

    UnregisterWallpaperHelperScheduledTask();
    _ = RunServiceControl("stop", serviceName);
    var deleteResult = RunServiceControl("delete", serviceName);
    if (deleteResult.ExitCode != 0)
    {
        Console.Error.WriteLine($"Service removal failed: {deleteResult.Output}");
        return deleteResult.ExitCode;
    }

    Console.WriteLine("OmniAsset Agent service stopped and removed.");
    return 0;
}

static (int ExitCode, string Output) RunServiceControl(params string[] arguments)
{
    var startInfo = new ProcessStartInfo
    {
        FileName = Path.Combine(Environment.SystemDirectory, "sc.exe"),
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };

    foreach (var argument in arguments)
        startInfo.ArgumentList.Add(argument);

    using var process = Process.Start(startInfo);
    if (process == null)
        return (1, "Could not start the Windows Service Control utility.");

    var output = process.StandardOutput.ReadToEnd();
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();
    return (process.ExitCode, string.Join(Environment.NewLine, output, error).Trim());
}

static void RegisterWallpaperHelperScheduledTask(string helperExePath)
{
    var psScript =
        $"$a = New-ScheduledTaskAction -Execute '{helperExePath.Replace("'", "''")}' -Argument '--apply-current-user'; " +
        "$t = New-ScheduledTaskTrigger -AtLogOn; " +
        "$p = New-ScheduledTaskPrincipal -GroupId 'BUILTIN\\Users' -RunLevel Limited; " +
        "$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances Parallel -Hidden; " +
        "Register-ScheduledTask -TaskName 'OmniAsset Wallpaper Helper' -Action $a -Trigger $t -Principal $p -Settings $s -Force | Out-Null";

    _ = Process.Start(new ProcessStartInfo
    {
        FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
        ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", psScript },
        UseShellExecute = false,
        CreateNoWindow = true
    })?.WaitForExit(10000);
}

static void UnregisterWallpaperHelperScheduledTask()
{
    _ = Process.Start(new ProcessStartInfo
    {
        FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
        ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", "Unregister-ScheduledTask -TaskName 'OmniAsset Wallpaper Helper' -Confirm:$false -ErrorAction SilentlyContinue" },
        UseShellExecute = false,
        CreateNoWindow = true
    })?.WaitForExit(10000);
}

static void HandleStatusCommand()
{
    Console.WriteLine("=== OmniAsset Agent Status ===");
    var vault = new CredentialVault();
    var creds = vault.LoadCredentials();

    if (creds == null)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("Status: Not Enrolled.");
        Console.ResetColor();
        Console.WriteLine("Run 'OmniAsset.Agent.exe enroll --server <URL> --token <TOKEN>' to bind this endpoint to a tenant.");
        return;
    }

    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("Status: Enrolled & Configured");
    Console.ResetColor();
    Console.WriteLine($"Server:             {creds.ServerUrl}");
    Console.WriteLine($"Device ID:          {creds.DeviceId}");
    Console.WriteLine($"Tenant ID:          {creds.TenantId}");
    Console.WriteLine($"Enrolled Date:      {creds.EnrolledAtUtc:yyyy-MM-dd HH:mm:ss} UTC");
    Console.WriteLine($"Heartbeat Interval: {creds.HeartbeatIntervalSeconds} seconds");
    Console.WriteLine($"Location Interval:  {creds.LocationIntervalMinutes} minutes");
    Console.WriteLine($"Location Tracking:  {(creds.LocationReportingEnabled ? "Enabled" : "Disabled")}");
    Console.WriteLine($"IP Location Fallback: {(creds.AllowIpGeolocationFallback ? "Enabled" : "Disabled")}");
    Console.WriteLine("DPAPI Vault File:   Protected and locked in %ProgramData%\\OmniAsset\\agent_vault.dat");
}

static string? GetCliOption(string[] args, string flag)
{
    for (int i = 0; i < args.Length - 1; i++)
    {
        if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase))
            return args[i + 1];
    }
    return null;
}

static string? TrimOrNull(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return null;
    return value.Trim();
}

static string? NormalizeEmailList(string? raw)
{
    if (string.IsNullOrWhiteSpace(raw)) return null;
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var list = new List<string>();
    foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        if (!string.IsNullOrWhiteSpace(part) && seen.Add(part))
            list.Add(part);
    }
    return list.Count == 0 ? null : string.Join(", ", list);
}
