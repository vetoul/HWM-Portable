using System.Net;
using System.Security.Cryptography;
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
        if (args is ["--aura-worker"]) return AuraWorker.Run();
        if (args is ["--peripheral-worker"]) return LightingWorker.RunPeripherals();
        if (args is ["--service"])
        {
            ServiceBase.Run(new HostService());
            return 0;
        }
        if (args is ["--check"] or ["--check", _])
            return Check(args.ElementAtOrDefault(1));
        if (args is ["--verify-guest", var folder])
            return VerifyGuest(folder);
        if (args is ["--pin-guest"])
            return PinGuest();
        if (args is ["--check-lights"] or ["--check-lights", "openrgb"])
        {
            try
            {
                var files = args.Length == 1 ? LightingFiles.Aura : LightingFiles.Peripherals;
                using var controller = files.Open();
                var zones = controller.Scan();
                using var output = Console.OpenStandardOutput();
                JsonSerializer.Serialize(output, new { Zones = zones.Length });
                return 0;
            }
            catch (Exception) { return 1; }
        }
        if (args is ["--linux"] or ["--linux", _])
            return new Application().Run(new LinuxWindow(args.ElementAtOrDefault(1)));
        if (args is ["--lighting"])
            return new Application().Run(new LightingWindow());
        if (args.Length != 0) return 2;

        return new Application().Run(new SetupWindow());
    }

    private sealed record PinRequest(string Address, int Port, string Fingerprint);

    private static int PinGuest()
    {
        try
        {
            using var input = Console.OpenStandardInput();
            var request = JsonSerializer.Deserialize<PinRequest>(input);
            if (request == null) return 2;
            var entry = Guest.PinAsync(IPAddress.Parse(request.Address), request.Port, request.Fingerprint)
                .GetAwaiter().GetResult();
            using var output = new System.IO.StreamWriter(Console.OpenStandardOutput());
            output.WriteLine(entry);
            return 0;
        }
        catch (CryptographicException) { return 3; }
        catch (Exception) { return 1; }
    }

    private static int VerifyGuest(string folder)
    {
        try
        {
            var sample = Guest.ApplyAsync(folder, false, CancellationToken.None).GetAwaiter().GetResult();
            using var output = Console.OpenStandardOutput();
            JsonSerializer.Serialize(output, new { sample.TotalMiB, sample.AvailableMiB, sample.MemoryHigh, sample.CpuMax });
            return 0;
        }
        catch (Exception) { return 1; }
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
