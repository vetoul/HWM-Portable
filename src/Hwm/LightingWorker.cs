using System.Diagnostics;
using System.IO;

namespace Hwm;

// Lighting must remain responsive even when a guest is offline and SSH is timing out.
internal static class LightingWorker
{
    // Some USB controllers are visible to a normal local account but not LocalService.
    // The optional task runs outside the interactive desktop, including after sign-out.
    public static int RunPeripherals()
    {
        if (!OpenRgbController.Installed) return 1;
        bool dark = true;
        long nextPoll = 0;
        bool Blackout()
        {
            var now = Environment.TickCount64;
            if (now >= nextPoll)
            {
                if (SessionPolicy.IsSignedIn() is bool signedIn) dark = !signedIn;
                nextPoll = now + 3000;
            }
            return dark;
        }

        Run(LightingFiles.Peripherals, Blackout, (message, failed) =>
        {
            EventLog.WriteEntry("HwmPortable", $"OpenRGB · {message}",
                failed ? EventLogEntryType.Warning : EventLogEntryType.Information, 104);
        }, CancellationToken.None);
        return 0;
    }

    public static void Run(LightingFiles files, Func<bool> blackout, Action<string, bool> report, CancellationToken stopping)
    {
        ILightController? controller = null;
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
                    var request = (File.GetLastWriteTimeUtc(files.Profile),
                        File.GetLastWriteTimeUtc(files.Preview), blackout());
                    if (request != previous || now >= until)
                    {
                        var profile = LightingFiles.Read<LightingProfile>(files.Profile);
                        var preview = LightingFiles.Read<LightPreview>(files.Preview);
                        if (request.Item3 || preview?.Until <= now || preview?.Until > now.AddSeconds(10))
                            preview = null;
                        until = preview?.Until ?? DateTimeOffset.MaxValue;
                        if (preview != null)
                        {
                            if (files.IsPeripheral && profile == null) throw new InvalidDataException();
                            // A preview cannot light a saved exception, even during unsaved edits.
                            if (profile != null && !profile.Matches(preview.Zones)) throw new InvalidDataException();
                            var zones = preview.Zones.Select((zone, i) => zone with
                                { AlwaysOff = zone.AlwaysOff || profile?.Zones[i].AlwaysOff == true }).ToArray();
                            profile = new LightingProfile(zones, "#FFFFFF");
                        }
                        if (profile != null)
                        {
                            controller ??= files.Open(stopping);
                            controller.Apply(profile, profile.Render(request.Item3, preview?.Selected));
                            report(preview != null ? "Identifying lights." :
                                request.Item3 ? "Blackout applied." : "Desktop lighting applied.", false);
                        }
                        else if (controller != null)
                        {
                            controller.Dispose();
                            controller = null;
                            report($"{files.Name} control released.", false);
                        }
                        previous = request;
                        failed = false;
                    }
                }
                catch (Exception error)
                {
                    controller?.Dispose();
                    controller = null;
                    previous = null;
                    if (!failed && !stopping.IsCancellationRequested)
                    {
                        var message = error is AuraUnavailableException
                            ? error.Message
                            : $"Lighting unavailable. Check {files.Name} and rescan the connected zones.";
                        report(message, true);
                    }
                    failed = true;
                }
                stopping.WaitHandle.WaitOne(!failed ? 400 : files.IsPeripheral ? 30000 : 5000);
            }
        }
        finally { controller?.Dispose(); }
    }
}
