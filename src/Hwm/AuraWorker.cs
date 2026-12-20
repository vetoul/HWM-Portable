using System.Diagnostics;
using System.IO;

namespace Hwm;

// A native fault in the Aura SDK can terminate its caller without a managed exception.
// Keep the SDK out of the service. Send one byte per lighting state change.
internal static class AuraWorker
{
    internal static async Task SuperviseAsync(Func<bool> blackout, CancellationToken stopping)
    {
        try
        {
            // At cold boot the vendor service may report Running before its devices are ready.
            var delay = 60000 - Environment.TickCount64;
            if (delay > 0) await Task.Delay((int)delay, stopping);

            var files = LightingFiles.Aura;
            while (!stopping.IsCancellationRequested)
            {
                if (!File.Exists(files.Profile) && !File.Exists(files.Preview))
                {
                    await Task.Delay(500, stopping);
                    continue;
                }

                try { await RunChildAsync(blackout, stopping); }
                catch (Exception) when (!stopping.IsCancellationRequested) { }
                if (stopping.IsCancellationRequested) break;

                try
                {
                    EventLog.WriteEntry("HwmPortable", "Aura worker stopped unexpectedly. Retrying in 30 seconds.",
                        EventLogEntryType.Warning, 104);
                }
                catch (Exception) { /* A log failure must not disable retries. */ }
                await Task.Delay(30000, stopping);
            }
        }
        catch (Exception) when (stopping.IsCancellationRequested) { }
    }

    private static async Task RunChildAsync(Func<bool> blackout, CancellationToken stopping)
    {
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--aura-worker")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
        }) ?? throw new IOException();
        try
        {
            using var pipe = child.StandardInput.BaseStream;
            bool? previous = null;
            while (!child.HasExited)
            {
                var dark = blackout();
                if (dark != previous)
                {
                    pipe.WriteByte(dark ? (byte)1 : (byte)0);
                    pipe.Flush();
                    previous = dark;
                }
                await Task.Delay(400, stopping);
            }
        }
        finally
        {
            // Closing the pipe lets the worker release vendor control on its STA thread.
            if (!child.WaitForExit(2000))
            {
                child.Kill();
                child.WaitForExit(1000);
            }
        }
    }

    internal static int Run()
    {
        if (!Console.IsInputRedirected) return 1;
        using var pipe = Console.OpenStandardInput();
        // Only this isolated process may exit on timeout. A blocked native call
        // cannot observe cancellation, so let the service start a fresh worker.
        using var stalled = new Timer(_ => Environment.Exit(2));
        return Listen(pipe, (blackout, stopping) =>
        {
            bool ReadMode()
            {
                stalled.Change(TimeSpan.FromMinutes(2), Timeout.InfiniteTimeSpan);
                return blackout();
            }

            LightingWorker.Run(LightingFiles.Aura, ReadMode, (text, failed) =>
                EventLog.WriteEntry("HwmPortable", text,
                    failed ? EventLogEntryType.Warning : EventLogEntryType.Information, 104), stopping);
        });
    }

    internal static int Listen(Stream pipe, Action<Func<bool>, CancellationToken> control)
    {
        using var stopped = new CancellationTokenSource();
        var state = pipe.ReadByte();
        if (state is not (0 or 1)) return 1;
        _ = Task.Run(() =>
        {
            try
            {
                int next;
                while ((next = pipe.ReadByte()) is 0 or 1)
                    Volatile.Write(ref state, next);
            }
            catch (IOException) { /* The service exited without closing the pipe. */ }
            finally { stopped.Cancel(); }
        });
        control(() => Volatile.Read(ref state) == 1, stopped.Token);
        return 0;
    }
}
