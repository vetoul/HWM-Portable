using System.IO;

namespace Hwm;

// Lighting must remain responsive even when a guest is offline and SSH is timing out.
internal static class LightingWorker
{
    public static void Run(Func<bool> blackout, Action<string, bool> report, CancellationToken stopping)
    {
        AuraController? controller = null;
        bool failed = false;
        (DateTime Profile, DateTime Preview, bool Dark)? previous = null;
        DateTimeOffset until = DateTimeOffset.MaxValue;
        try
        {
            while (!stopping.IsCancellationRequested)
            {
                try
                {
                    var now = DateTimeOffset.UtcNow;
                    var request = (File.GetLastWriteTimeUtc(LightingFiles.Profile),
                        File.GetLastWriteTimeUtc(LightingFiles.Preview), blackout());
                    if (request != previous || now >= until)
                    {
                        var profile = LightingFiles.Read<LightingProfile>(LightingFiles.Profile);
                        var preview = LightingFiles.Read<LightPreview>(LightingFiles.Preview);
                        if (request.Item3 || preview?.Until <= now || preview?.Until > now.AddSeconds(10))
                            preview = null;
                        until = preview?.Until ?? DateTimeOffset.MaxValue;
                        if (preview != null)
                        {
                            // A preview cannot light a saved exception, even during unsaved edits.
                            if (profile != null && !profile.Matches(preview.Zones)) throw new InvalidDataException();
                            var zones = preview.Zones.Select((zone, i) => zone with
                                { AlwaysOff = zone.AlwaysOff || profile?.Zones[i].AlwaysOff == true }).ToArray();
                            profile = new LightingProfile(zones, "#FFFFFF");
                        }
                        if (profile != null)
                        {
                            controller ??= new AuraController();
                            controller.Apply(profile, profile.Render(request.Item3, preview?.Selected));
                            report(preview != null ? "Identifying lights." :
                                request.Item3 ? "Blackout applied." : "Desktop lighting applied.", false);
                        }
                        else if (controller != null)
                        {
                            controller.Dispose();
                            controller = null;
                            report("Vendor control restored.", false);
                        }
                        previous = request;
                        failed = false;
                    }
                }
                catch (Exception)
                {
                    controller?.Dispose();
                    controller = null;
                    previous = null;
                    if (!failed) report("Lighting unavailable. Check Aura and rescan the connected zones.", true);
                    failed = true;
                }
                stopping.WaitHandle.WaitOne(failed ? 5000 : 400);
            }
        }
        finally { controller?.Dispose(); }
    }
}
