using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Media;

namespace Hwm;

// The optional portable CLI runs once per scan or update. No background SDK server,
// user plugins or shared vendor profiles are required.
internal sealed class OpenRgbController(CancellationToken stopping) : ILightController
{
    private static readonly string Root = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "HWM Portable OpenRGB");
    private static readonly string Settings = Path.Join(Root, "detectors.json");
    private static readonly string Executable = Path.Join(Root, "OpenRGB Windows 64-bit", "OpenRGB.exe");
    public static bool Installed => File.Exists(Settings) && File.Exists(Executable);

    public Zone[] Scan() => Run([]).Select(device => device.Zone).ToArray();

    public void Apply(LightingProfile profile, Color[] colors)
    {
        if (!profile.Matches(Scan()) || colors.Length != profile.Zones.Length || colors.Length == 0)
            throw new InvalidDataException();
        var args = new List<string>();
        for (int i = 0; i < colors.Length; i++)
        {
            var color = colors[i];
            args.AddRange(["--device", profile.Zones[i].Device, "--mode"]);
            if (color == Colors.Black) args.Add("Off");
            else args.AddRange(["Static", "--color", $"{color.R:X2}{color.G:X2}{color.B:X2}", "--brightness", "50"]);
        }

        var applied = Run(args);
        if (!profile.Matches(applied.Select(device => device.Zone).ToArray())) throw new InvalidDataException();
        for (int i = 0; i < colors.Length; i++)
            if (applied[i].Mode != (colors[i] == Colors.Black ? "Off" : "Static"))
                throw new InvalidDataException();
    }

    private (Zone Zone, string Mode)[] Run(IEnumerable<string> arguments)
    {
        if (!Installed) throw new FileNotFoundException();
        var temp = Directory.CreateTempSubdirectory("hwm-lights-");
        try
        {
            File.Copy(Settings, Path.Join(temp.FullName, "OpenRGB.json"));
            var start = new ProcessStartInfo(Executable)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetDirectoryName(Executable)!,
                ArgumentList = { "--config", temp.FullName, "--noautoconnect" }
            };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            start.ArgumentList.Add("--save-profile");
            start.ArgumentList.Add("snapshot");
            stopping.ThrowIfCancellationRequested();
            using var child = Process.Start(start) ?? throw new IOException();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            try { child.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException)
            {
                if (!child.HasExited) child.Kill();
                child.WaitForExit(1500);
                throw;
            }
            if (child.ExitCode != 0) throw new IOException();
            return ReadSnapshot(File.ReadAllText(Path.Join(temp.FullName, "profiles", "snapshot.json")));
        }
        finally { temp.Delete(recursive: true); }
    }

    internal static (Zone Zone, string Mode)[] ReadSnapshot(string json)
    {
        using var snapshot = JsonDocument.Parse(json);
        var devices = new List<(Zone Zone, string Mode)>();
        foreach (var controller in snapshot.RootElement.GetProperty("controllers").EnumerateArray())
        {
            var kind = controller.GetProperty("type").GetInt32() switch
            {
                5 => "Keyboard", 6 => "Mouse", _ => throw new InvalidDataException()
            };
            var name = controller.GetProperty("display_name").GetString();
            if (string.IsNullOrEmpty(name)) name = controller.GetProperty("name").GetString();
            // The CLI treats numeric prefixes as indices and matches other names by substring.
            if (name is not { Length: >= 2 and <= 128 } || !char.IsAsciiLetter(name[0]) ||
                name.Any(c => c < ' ' || c > '~' || c == '"') ||
                devices.Any(d => d.Zone.Device.Contains(name, StringComparison.OrdinalIgnoreCase) ||
                    name.Contains(d.Zone.Device, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException();

            var modes = controller.GetProperty("modes").EnumerateArray()
                .Select(m => m.GetProperty("name").GetString()).ToArray();
            if (!modes.Contains("Off") || !modes.Contains("Static")) throw new InvalidDataException();
            var active = controller.GetProperty("active_mode").GetInt32();
            devices.Add((new Zone(name, kind), modes[active] ?? ""));
        }
        return devices.OrderBy(d => d.Zone.Device, StringComparer.Ordinal).ToArray();
    }

    public void Dispose() { }
}
