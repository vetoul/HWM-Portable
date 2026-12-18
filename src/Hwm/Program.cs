using System.ServiceProcess;
using System.Text.Json;
using System.Windows;
using Hwm.Host;

namespace Hwm;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--service"])
        {
            ServiceBase.Run(new HostService());
            return 0;
        }
        if (args is ["--check"] or ["--check", _])
            return Check(args.ElementAtOrDefault(1));
        if (args.Length != 0) return 2;

        return new Application().Run(new SetupWindow());
    }

    // Keep adapter names, network addresses and paths out of support reports.
    private static int Check(string? path)
    {
        var host = WindowsHost.Scan();
        var folder = path is null ? null : StorageFolder.Check(path);
        var result = new
        {
            Status = host.HyperV.Status.ToString(),
            host.HyperV.Guidance,
            host.Memory,
            Adapters = host.Adapters?.Length,
            Connected = host.Adapters?.Count(a => a.Connected),
            Switches = host.Switches?.Length,
            Volumes = host.Volumes.Select(v => new { v.Capacity, v.Free }),
            Folder = folder
        };
        using var output = Console.OpenStandardOutput();
        JsonSerializer.Serialize(output, result);
        return folder?.Problem is null ? 0 : 1;
    }
}
