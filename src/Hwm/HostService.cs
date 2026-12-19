using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using Hwm.Host;

namespace Hwm;

internal sealed class HostService : ServiceBase
{
    private readonly CancellationTokenSource stopping = new();
    private readonly SessionPolicy policy = new();
    private readonly Dictionary<string, Guid> boots = new();
    private long protectUntil;
    private Task? observer;
    private Thread? lights;
    private volatile bool dark = true;

    public HostService()
    {
        ServiceName = "HwmPortable";
        AutoLog = false;
        CanHandleSessionChangeEvent = true;
    }

    protected override void OnStart(string[] args)
    {
        lights = new Thread(() => LightingWorker.Run(LightingFiles.Aura, () => dark, (text, failed) =>
            EventLog.WriteEntry(text, failed ? EventLogEntryType.Warning : EventLogEntryType.Information, 104),
            stopping.Token)) { IsBackground = true };
        lights.SetApartmentState(ApartmentState.STA);
        lights.Start();
        observer = Task.Run(() => ObserveAsync(stopping.Token));
    }

    protected override void OnSessionChange(SessionChangeDescription change)
    {
        if (change.Reason is SessionChangeReason.SessionLogon or SessionChangeReason.SessionUnlock)
            Interlocked.Exchange(ref protectUntil, Environment.TickCount64 + 30000);
    }

    private async Task ObserveAsync(CancellationToken cancellation)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        HyperVStatus? last = null;
        bool? lastMode = null;
        int? failures = null;
        long nextCheck = 0;
        try
        {
            await using var checks = new GuestChecks(UpdateGuestsAsync);
            do
            {
                var now = Environment.TickCount64;
                if (now >= nextCheck)
                {
                    var status = WindowsHost.ReadHyperV().Status;
                    if (last != status)
                        EventLog.WriteEntry($"Hyper-V readiness changed to {status}.", EventLogEntryType.Information, 100);
                    last = status;
                    nextCheck = now + 60000;
                }

                var presence = now < Interlocked.Read(ref protectUntil) ? true : SessionPolicy.IsSignedIn();
                if (presence.HasValue) dark = !presence.Value;
                bool server = policy.ShouldUseServer(presence, now);
                if (lastMode != server)
                    EventLog.WriteEntry(server ? "Server Mode requested." : "Windows priority requested.",
                        EventLogEntryType.Information, 101);
                lastMode = server;
                if (await checks.PollAsync(server, now, cancellation) is not int failed) continue;
                if (failures != failed && (failed > 0 || failures > 0))
                    EventLog.WriteEntry(failed > 0 ? $"Guests awaiting verification: {failed}." : "Guest checks recovered.",
                        failed > 0 ? EventLogEntryType.Warning : EventLogEntryType.Information, 102);
                failures = failed;
            } while (await timer.WaitForNextTickAsync(cancellation));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception)
        {
            ExitCode = 1064;
            Stop();
        }
    }

    private async Task<int> UpdateGuestsAsync(bool server, CancellationToken cancellation)
    {
        var root = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HWM Portable Guests");
        string[] folders;
        try
        {
            folders = Directory.GetDirectories(root).Where(p => Guid.TryParseExact(Path.GetFileName(p), "D", out _)).ToArray();
        }
        catch (DirectoryNotFoundException) { return 0; }
        catch (UnauthorizedAccessException) { return 1; }
        catch (IOException) { return 1; }

        var checks = await Task.WhenAll(folders.Select(async folder =>
        {
            try { return (await Guest.ApplyAsync(folder, server, cancellation)).Boot; }
            catch (Exception) { return Guid.Empty; }
        }));
        if (cancellation.IsCancellationRequested) return 0;
        for (int i = 0; i < folders.Length; i++)
        {
            if (checks[i] == Guid.Empty) continue;
            if (!boots.TryGetValue(folders[i], out var boot) || boot != checks[i])
                EventLog.WriteEntry("Verified a guest boot and its workload policy.", EventLogEntryType.Information, 103);
            boots[folders[i]] = checks[i];
        }
        return checks.Count(result => result == Guid.Empty);
    }

    protected override void OnStop() => stopping.Cancel();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stopping.Cancel();
            lights?.Join(TimeSpan.FromSeconds(3));
            observer?.Wait(TimeSpan.FromSeconds(5));
            stopping.Dispose();
        }
        base.Dispose(disposing);
    }
}
