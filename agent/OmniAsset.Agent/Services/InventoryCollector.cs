using System.ComponentModel;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using OmniAsset.Agent.Models;

namespace OmniAsset.Agent.Services;

public class InventoryCollector
{
    public const string CurrentAgentVersion = "1.1.0";

    private readonly ILogger<InventoryCollector>? _logger;
    private readonly object _cpuSync = new();
    private ulong? _previousIdleTime;
    private ulong? _previousKernelTime;
    private ulong? _previousUserTime;

    public InventoryCollector(ILogger<InventoryCollector>? logger = null)
    {
        _logger = logger;
    }

    public SystemInventory CollectInventory()
    {
        var (operatingSystem, osVersion, osBuild) = GetOperatingSystemInfo();
        var (cpuName, cores, logical) = GetCpuInfo();
        var (totalRamBytes, totalRamGb) = GetMemoryInfo();
        var (diskCapGb, diskFreeGb, drives) = GetDiskInfo();
        var memoryModules = GetMemoryModules();
        var (ip, mac) = GetNetworkInfo();
        var (serial, bios) = GetSystemSerialAndBios();

        return new SystemInventory(
            Hostname: Environment.MachineName,
            OperatingSystem: operatingSystem,
            OsVersion: osVersion,
            OsBuild: osBuild,
            Architecture: RuntimeInformation.OSArchitecture.ToString(),
            CpuName: cpuName,
            CpuCores: cores,
            LogicalProcessors: logical,
            TotalRamBytes: totalRamBytes,
            TotalRamGb: totalRamGb,
            DiskCapacityGb: diskCapGb,
            DiskFreeSpaceGb: diskFreeGb,
            Drives: drives,
            MemoryModules: memoryModules,
            PrimaryIpAddress: ip,
            MacAddress: mac,
            SystemSerialNumber: serial,
            BiosVersion: bios,
            AgentVersion: CurrentAgentVersion,
            BootTimeUtc: DateTime.UtcNow.AddMilliseconds(-Environment.TickCount64)
        );
    }

    public (double CpuUsage, double RamUsage, double DiskUsage) CollectUtilizationMetrics() =>
        (Math.Round(GetCpuUsagePercent(), 1), Math.Round(GetRamUsagePercent(), 1), Math.Round(GetPrimaryDiskUsagePercent(), 1));

    private (string Caption, string Version, string Build) GetOperatingSystemInfo()
    {
        var caption = RuntimeInformation.OSDescription;
        var version = Environment.OSVersion.Version.ToString();
        var build = Environment.OSVersion.Version.Build.ToString();

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem");
            foreach (ManagementObject operatingSystem in searcher.Get())
            {
                caption = operatingSystem["Caption"]?.ToString()?.Trim() ?? caption;
                version = operatingSystem["Version"]?.ToString()?.Trim() ?? version;
                build = operatingSystem["BuildNumber"]?.ToString()?.Trim() ?? build;
                break;
            }
        }
        catch (ManagementException ex)
        {
            LogCollectionFailure("Operating system inventory", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            LogCollectionFailure("Operating system inventory", ex);
        }
        catch (COMException ex)
        {
            LogCollectionFailure("Operating system inventory", ex);
        }

        return (caption, version, build);
    }

    private (string CpuName, int Cores, int LogicalProcessors) GetCpuInfo()
    {
        var name = "Unavailable";
        var cores = 0;
        var logicalProcessors = 0;

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
            foreach (ManagementObject processor in searcher.Get())
            {
                name = processor["Name"]?.ToString()?.Trim() ?? name;
                if (int.TryParse(processor["NumberOfCores"]?.ToString(), out var parsedCores))
                    cores += parsedCores;
                if (int.TryParse(processor["NumberOfLogicalProcessors"]?.ToString(), out var parsedLogicalProcessors))
                    logicalProcessors += parsedLogicalProcessors;
            }
        }
        catch (ManagementException ex)
        {
            LogCollectionFailure("CPU inventory", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            LogCollectionFailure("CPU inventory", ex);
        }
        catch (COMException ex)
        {
            LogCollectionFailure("CPU inventory", ex);
        }

        if (logicalProcessors == 0)
            logicalProcessors = Environment.ProcessorCount;

        return (name, cores, logicalProcessors);
    }

    private (long TotalBytes, double TotalGb) GetMemoryInfo()
    {
        if (!OperatingSystem.IsWindows())
        {
            LogCollectionFailure("Memory inventory", new PlatformNotSupportedException("Windows memory metrics are unavailable."));
            return (0, 0);
        }

        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
        {
            LogCollectionFailure("Memory inventory", new Win32Exception(Marshal.GetLastWin32Error()));
            return (0, 0);
        }

        return (checked((long)status.TotalPhysical), Math.Round(status.TotalPhysical / 1024d / 1024d / 1024d, 2));
    }

    private (double TotalCapacityGb, double FreeSpaceGb, IReadOnlyList<DriveInventory> Drives) GetDiskInfo()
    {
        try
        {
            var drives = DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .Select(d => new DriveInventory(
                    d.Name,
                    d.TotalSize,
                    d.AvailableFreeSpace,
                    d.DriveFormat))
                .ToList();
            return (ToGb(drives.Sum(d => d.TotalBytes)), ToGb(drives.Sum(d => d.FreeBytes)), drives);
        }
        catch (IOException ex)
        {
            LogCollectionFailure("Disk inventory", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            LogCollectionFailure("Disk inventory", ex);
        }
        catch (ArgumentException ex)
        {
            LogCollectionFailure("Disk inventory", ex);
        }

        return (0, 0, Array.Empty<DriveInventory>());
    }

    private IReadOnlyList<MemoryModuleInventory> GetMemoryModules()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Capacity, Speed, Manufacturer, PartNumber, DeviceLocator FROM Win32_PhysicalMemory");
            return searcher.Get()
                .Cast<ManagementObject>()
                .Select(module => new MemoryModuleInventory(
                    long.TryParse(module["Capacity"]?.ToString(), out var capacity) ? capacity : 0,
                    int.TryParse(module["Speed"]?.ToString(), out var speed) ? speed : null,
                    module["Manufacturer"]?.ToString()?.Trim(),
                    module["PartNumber"]?.ToString()?.Trim(),
                    module["DeviceLocator"]?.ToString()?.Trim()))
                .Where(module => module.CapacityBytes > 0)
                .ToList();
        }
        catch (ManagementException ex)
        {
            LogCollectionFailure("Memory module inventory", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            LogCollectionFailure("Memory module inventory", ex);
        }
        catch (COMException ex)
        {
            LogCollectionFailure("Memory module inventory", ex);
        }

        return Array.Empty<MemoryModuleInventory>();
    }

    private (string PrimaryIp, string MacAddress) GetNetworkInfo()
    {
        try
        {
            var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(networkInterface => networkInterface.OperationalStatus == OperationalStatus.Up
                    && networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .OrderByDescending(networkInterface => networkInterface.Speed);

            foreach (var networkInterface in interfaces)
            {
                var ipv4 = networkInterface.GetIPProperties().UnicastAddresses
                    .FirstOrDefault(address => address.Address.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(address.Address)
                        && !address.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal));

                if (ipv4 == null)
                    continue;

                var mac = string.Join("-", networkInterface.GetPhysicalAddress()
                    .GetAddressBytes()
                    .Select(value => value.ToString("X2")));
                return (ipv4.Address.ToString(), mac);
            }
        }
        catch (NetworkInformationException ex)
        {
            LogCollectionFailure("Network inventory", ex);
        }
        catch (SocketException ex)
        {
            LogCollectionFailure("Network inventory", ex);
        }

        return (string.Empty, string.Empty);
    }

    private (string Serial, string? Bios) GetSystemSerialAndBios()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT SerialNumber, SMBIOSBIOSVersion FROM Win32_BIOS");
            foreach (ManagementObject bios in searcher.Get())
            {
                var serial = bios["SerialNumber"]?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(serial) ||
                    serial.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase))
                    serial = "Unavailable";

                return (serial, bios["SMBIOSBIOSVersion"]?.ToString()?.Trim());
            }
        }
        catch (ManagementException ex)
        {
            LogCollectionFailure("System serial inventory", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            LogCollectionFailure("System serial inventory", ex);
        }
        catch (COMException ex)
        {
            LogCollectionFailure("System serial inventory", ex);
        }

        return ("Unavailable", null);
    }

    private double GetCpuUsagePercent()
    {
        if (!OperatingSystem.IsWindows())
            return 0;

        if (!GetSystemTimes(out var idle, out var kernel, out var user))
        {
            LogCollectionFailure("CPU utilization", new Win32Exception(Marshal.GetLastWin32Error()));
            return 0;
        }

        var idleValue = ToUInt64(idle);
        var kernelValue = ToUInt64(kernel);
        var userValue = ToUInt64(user);

        lock (_cpuSync)
        {
            var previousIdle = _previousIdleTime;
            var previousKernel = _previousKernelTime;
            var previousUser = _previousUserTime;
            _previousIdleTime = idleValue;
            _previousKernelTime = kernelValue;
            _previousUserTime = userValue;

            if (!previousIdle.HasValue || !previousKernel.HasValue || !previousUser.HasValue)
                return 0;

            var idleDelta = idleValue - previousIdle.Value;
            var totalDelta = (kernelValue - previousKernel.Value) + (userValue - previousUser.Value);
            if (totalDelta == 0 || idleDelta > totalDelta)
                return 0;

            return Math.Clamp((double)(totalDelta - idleDelta) / totalDelta * 100, 0, 100);
        }
    }

    private double GetRamUsagePercent()
    {
        if (!OperatingSystem.IsWindows())
            return 0;

        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
        {
            LogCollectionFailure("Memory utilization", new Win32Exception(Marshal.GetLastWin32Error()));
            return 0;
        }

        return Math.Clamp(status.MemoryLoad, 0, 100);
    }

    private double GetPrimaryDiskUsagePercent()
    {
        try
        {
            var systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
            var drive = DriveInfo.GetDrives().FirstOrDefault(candidate =>
                candidate.DriveType == DriveType.Fixed
                && candidate.IsReady
                && string.Equals(candidate.Name, systemRoot, StringComparison.OrdinalIgnoreCase));

            if (drive == null || drive.TotalSize <= 0)
                return 0;

            var usedBytes = drive.TotalSize - drive.AvailableFreeSpace;
            return Math.Clamp((double)usedBytes / drive.TotalSize * 100, 0, 100);
        }
        catch (IOException ex)
        {
            LogCollectionFailure("Disk utilization", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            LogCollectionFailure("Disk utilization", ex);
        }

        return 0;
    }

    private void LogCollectionFailure(string metric, Exception exception)
    {
        if (_logger != null)
            _logger.LogWarning(exception, "Could not collect {Metric}.", metric);
        else
            System.Diagnostics.Trace.TraceWarning("Could not collect {0}: {1}", metric, exception.Message);
    }

    private static double ToGb(long bytes) => Math.Round(bytes / 1024d / 1024d / 1024d, 2);

    private static ulong ToUInt64(FileTime value) => ((ulong)value.High << 32) | value.Low;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}
