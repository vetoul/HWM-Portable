using System.IO;
using System.Text.Json;
using System.Windows.Media;

namespace Hwm;

internal sealed record Zone(string Device, string Name, string Group = "", bool AlwaysOff = false);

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

internal static class LightingFiles
{
    private static readonly string Root = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "HWM Portable Lighting");
    public static readonly string Profile = Path.Join(Root, "profile.json");
    public static readonly string Preview = Path.Join(Root, "preview.json");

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

    public static void Disable()
    {
        if (!Directory.Exists(Root)) return;
        if (File.GetAttributes(Root).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
        File.Delete(Preview);
        File.Delete(Profile);
    }
}
