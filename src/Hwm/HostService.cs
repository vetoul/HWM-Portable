using System.Diagnostics;
using System.ServiceProcess;
using Hwm.Host;

namespace Hwm;

internal sealed class HostService : ServiceBase
{
    private readonly CancellationTokenSource stopping = new();
    private Task? observer;

    public HostService()
    {
        ServiceName = "HwmPortable";
        AutoLog = false;
    }

    protected override void OnStart(string[] args)
    {
        observer = Task.Run(() => ObserveAsync(stopping.Token));
    }

    private async Task ObserveAsync(CancellationToken cancellation)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        HyperVStatus? last = null;
        try
        {
            do
            {
                var status = WindowsHost.ReadHyperV().Status;
                if (status == last) continue;

                EventLog.WriteEntry($"Hyper-V readiness changed to {status}.", EventLogEntryType.Information, 100);
                last = status;
            } while (await timer.WaitForNextTickAsync(cancellation));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception)
        {
            // SCM must not report a healthy service after its only worker exits.
            ExitCode = 1064;
            Stop();
        }
    }

    protected override void OnStop() => stopping.Cancel();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stopping.Cancel();
            observer?.Wait(TimeSpan.FromSeconds(5));
            stopping.Dispose();
        }
        base.Dispose(disposing);
    }
}
