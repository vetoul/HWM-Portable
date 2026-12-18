namespace Hwm;

// The session and lighting loop keeps polling while guests apply a policy.
// Cancel stale work before requesting a different mode from the same guests.
internal sealed class GuestChecks(Func<bool, CancellationToken, Task<int>> apply) : IAsyncDisposable
{
    private bool? requested;
    private long nextCheck;
    private Task<int>? pending;
    private CancellationTokenSource? stop;

    public async ValueTask<int?> PollAsync(bool server, long now, CancellationToken cancellation)
    {
        int? failures = null;
        if (requested != server)
        {
            await CancelPendingAsync();
        }
        else if (pending is not null)
        {
            if (!pending.IsCompleted) return null;
            failures = await pending;
            pending = null;
            stop?.Dispose();
            stop = null;
            if (failures > 0) nextCheck = now + 15000;
        }

        if (requested != server || now >= nextCheck)
        {
            requested = server;
            nextCheck = now + 30000;
            stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            pending = apply(server, stop.Token);
        }
        return failures;
    }

    private async ValueTask CancelPendingAsync()
    {
        if (stop is null) return;
        stop.Cancel();
        try
        {
            if (pending is not null) await pending;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            stop.Dispose();
            stop = null;
            pending = null;
        }
    }

    public ValueTask DisposeAsync() => CancelPendingAsync();
}
