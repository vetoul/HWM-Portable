using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace Hwm;

// Keep Aura's COM objects on the thread that created them. Only the service takes control.
internal sealed class AuraController : ILightController
{
    private readonly dynamic sdk;
    private readonly List<dynamic> devices = [];
    private readonly List<dynamic> leds = [];
    private bool controlling;
    public Zone[] Zones { get; private set; } = [];

    public AuraController()
    {
        var type = Type.GetTypeFromProgID("aura.sdk.1") ?? throw new NotSupportedException();
        sdk = Activator.CreateInstance(type) ?? throw new NotSupportedException();
    }

    public Zone[] Scan()
    {
        var zones = new List<Zone>();
        foreach (dynamic device in sdk.Enumerate(0u))
        {
            devices.Add(device);
            string name = device.Name;
            foreach (dynamic light in device.Lights)
            {
                leds.Add(light);
                zones.Add(new Zone(name, light.Name));
            }
        }
        Zones = zones.ToArray();
        return Zones;
    }

    public void Apply(LightingProfile profile, Color[] colors)
    {
        if (!controlling)
        {
            sdk.SwitchMode();
            controlling = true;
            Scan();
        }
        if (!profile.Matches(Zones) || colors.Length != leds.Count) throw new InvalidDataException();
        for (var i = 0; i < leds.Count; i++)
        {
            leds[i].Red = colors[i].R;
            leds[i].Green = colors[i].G;
            leds[i].Blue = colors[i].B;
        }
        foreach (var device in devices) device.Apply();
    }

    public void Dispose()
    {
        try { if (controlling) sdk.ReleaseControl(0u); }
        catch (COMException) { }
        foreach (object item in leds.Concat(devices))
            Marshal.ReleaseComObject(item);
        Marshal.ReleaseComObject((object)sdk);
    }
}
