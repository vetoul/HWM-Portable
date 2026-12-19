using System.IO;
using System.Text.Json;
using System.Windows.Media;

namespace Hwm;

internal sealed record Zone(string Device, string Name, string Group = "", bool AlwaysOff = false);

// Keep the source index even if two SDK entries have the same name.
internal sealed record LightRow(int Index, Zone Zone)
{
    public string Controller => Zone.Device;
    public string Label
    {
        get
        {
            var prefix = Zone.Device + "_";
            if (Zone.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(Zone.Name.AsSpan(prefix.Length), out var number))
                return $"LED {number}";
            return Zone.Name;
        }
    }

    public string Title => Zone.Group.Length == 0 ? Label : Zone.Group;
    public string Detail => (Zone.Group.Length == 0 ? "" : Label + " · ") +
        (Zone.AlwaysOff ? "Always off" : "Desktop color");
}

internal sealed record LightingProfile(Zone[] Zones, string Color)
{
    public bool Matches(Zone[] connected) => Zones.Length == connected.Length &&
        Zones.Zip(connected).All(pair => pair.First.Device == pair.Second.Device && pair.First.Name == pair.Second.Name);

    public Color[] Render(bool blackout, int[]? identify)
    {
        var color = (Color)ColorConverter.ConvertFromString(Color);
        return Zones.Select((zone, index) =>
        {
            if (blackout || zone.AlwaysOff) return Colors.Black;
            if (identify is null) return color;
            return identify.Contains(index) ? Colors.White : Colors.Black;
        }).ToArray();
    }
}

internal sealed record LightPreview(Zone[] Zones, int[] Selected, DateTimeOffset Until);

internal interface ILightController : IDisposable
{
    Zone[] Scan();
    void Apply(LightingProfile profile, Color[] colors);
}

internal sealed class LightingFiles(bool peripherals)
{
    public static readonly LightingFiles Aura = new(false);
    public static readonly LightingFiles Peripherals = new(true);
    public bool IsPeripheral => peripherals;
    public string Name => peripherals ? "OpenRGB" : "ASUS Aura";

    public ILightController Open(CancellationToken stopping = default) =>
        peripherals ? new OpenRgbController(stopping) : new AuraController();

    private static readonly string Root = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "HWM Portable Lighting");
    public string Profile => Path.Join(Root, peripherals ? "peripheral-profile.json" : "profile.json");
    public string Preview => Path.Join(Root, peripherals ? "peripheral-preview.json" : "preview.json");

    public static T? Read<T>(string file) where T : class =>
        File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file)) : null;

    public static void Write<T>(string file, T settings)
    {
        var folder = Directory.CreateDirectory(Root);
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
        var temp = Path.Join(Root, Path.GetRandomFileName());
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew))
                JsonSerializer.Serialize(stream, settings);
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }

    public void Disable()
    {
        if (!Directory.Exists(Root)) return;
        if (File.GetAttributes(Root).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
        File.Delete(Preview);
        File.Delete(Profile);
    }
}
