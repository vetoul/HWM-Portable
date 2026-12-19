using System.Management;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace Hwm.Host;

public sealed record Memory(ulong? Installed, ulong? Usable, ulong? Available);
public sealed record Adapter(string Name, bool Connected);
public sealed record Volume(string Root, long Capacity, long Free);

public sealed record Inventory(HyperV HyperV, Memory Memory, Adapter[]? Adapters,
    string[]? Switches, Volume[] Volumes);

public static class WindowsHost
{
    public static Inventory Scan()
    {
        var hyperV = ReadHyperV();
        return new(hyperV, ReadMemory(), ReadAdapters(),
            hyperV.ManagementRunning is true ? ReadSwitches() : null, ReadVolumes());
    }

    public static HyperV ReadHyperV()
    {
        var system = Query("SELECT HypervisorPresent FROM Win32_ComputerSystem")?.FirstOrDefault();
        var processors = Query("SELECT VMMonitorModeExtensions, SecondLevelAddressTranslationExtensions, " +
            "VirtualizationFirmwareEnabled FROM Win32_Processor");
        var os = Query("SELECT DataExecutionPrevention_Available FROM Win32_OperatingSystem")?.FirstOrDefault();
        var features = Query("SELECT Name, InstallState FROM Win32_OptionalFeature WHERE Name LIKE 'Microsoft-Hyper-V%'");

        bool? Enabled(string name) => features?.FirstOrDefault(f => (string)f["Name"] == name)?["InstallState"] switch
        {
            1u => true,
            2u or 3u => false,
            _ => null
        };

        bool? AllProcessors(string property)
        {
            if (processors is not { Length: > 0 }) return null;
            if (processors.Any(p => p[property] is false)) return false;
            return processors.All(p => p[property] is true) ? true : null;
        }

        return new()
        {
            HypervisorRunning = system?["HypervisorPresent"] as bool?,
            CpuSupported = AllProcessors("VMMonitorModeExtensions") & AllProcessors("SecondLevelAddressTranslationExtensions"),
            FirmwareEnabled = AllProcessors("VirtualizationFirmwareEnabled"),
            DataExecutionPrevention = os?["DataExecutionPrevention_Available"] as bool?,
            PlatformEnabled = Enabled("Microsoft-Hyper-V-Hypervisor") & Enabled("Microsoft-Hyper-V-Services"),
            PowerShellEnabled = Enabled("Microsoft-Hyper-V-Management-PowerShell"),
            ManagementRunning = IsRunning("vmms")
        };
    }

    public static bool? IsRunning(string name)
    {
        using var service = new ServiceController(name);
        try { return service.Status == ServiceControllerStatus.Running; }
        catch (InvalidOperationException) { return null; }
    }

    public static DateTime? AuraStartedUtc()
    {
        var service = Query("SELECT ProcessId FROM Win32_Service WHERE Name='LightingService' AND State='Running'")
            ?.FirstOrDefault();
        if (service?["ProcessId"] is not uint id || id == 0) return null;
        var process = Query($"SELECT CreationDate FROM Win32_Process WHERE ProcessId={id}")?.FirstOrDefault();
        return process?["CreationDate"] is string date
            ? ManagementDateTimeConverter.ToDateTime(date).ToUniversalTime() : null;
    }

    private static Memory ReadMemory()
    {
        var modules = Query("SELECT Capacity FROM Win32_PhysicalMemory");
        var os = Query("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem")?.FirstOrDefault();
        ulong? installed = modules is { Length: > 0 } && modules.All(m => m["Capacity"] is ulong)
            ? modules.Aggregate(0UL, (total, m) => total + (ulong)m["Capacity"]) : null;
        return new(installed, (os?["TotalVisibleMemorySize"] as ulong?) * 1024,
            (os?["FreePhysicalMemory"] as ulong?) * 1024);
    }

    // Match Get-NetAdapter's default view. Hidden miniports aren't setup choices.
    private static Adapter[]? ReadAdapters() =>
        Query("SELECT Name, InterfaceOperationalStatus FROM MSFT_NetAdapter WHERE Hidden=FALSE", @"root\StandardCimv2")
            ?.Select(a => new Adapter((string)a["Name"], a["InterfaceOperationalStatus"] is 1u))
            .OrderByDescending(a => a.Connected).ThenBy(a => a.Name).ToArray();

    private static string[]? ReadSwitches() =>
        Query("SELECT ElementName FROM Msvm_VirtualEthernetSwitch", @"root\virtualization\v2")
            ?.Select(row => row["ElementName"]).OfType<string>().Order().ToArray();

    private static Volume[] ReadVolumes()
    {
        List<Volume> volumes = [];
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                    volumes.Add(new(drive.Name, drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // One inaccessible volume must not hide other storage choices.
            }
        }
        return volumes.ToArray();
    }

    // Materialize only the selected fields and release WMI objects before returning.
    private static Dictionary<string, object>[]? Query(string query, string scope = @"root\cimv2")
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query);
            searcher.Options.Timeout = TimeSpan.FromSeconds(10);
            using var rows = searcher.Get();
            List<Dictionary<string, object>> results = [];
            foreach (ManagementBaseObject row in rows)
            {
                using (row)
                    results.Add(row.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => p.Value,
                        StringComparer.OrdinalIgnoreCase));
            }
            return results.ToArray();
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException)
        {
            return null;
        }
    }
}
