using VantaPlayer.Core.Diagnostics;

namespace VantaPlayer.Core.Concurrency;

/// <summary>
/// Runs actions one at a time, in the order they were posted, on a dedicated background thread.
/// Native playback calls can block, so they run here instead of on the UI thread - and because they are strictly
/// ordered, "stop the old video" can never overtake or follow "open the new video" out of sequence.
/// </summary>
public sealed class SerialWorker : IDisposable
{
    private readonly System.Collections.Concurrent.BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private int _disposed;

    public SerialWorker(string name)
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = name };
        _thread.Start();
    }

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Queues work. Returns false (and does nothing) after the worker has been disposed.</summary>
    public bool Post(Action work)
    {
        if (IsDisposed) return false;
        try
        {
            _queue.Add(work);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false; // completed while we were adding
        }
    }

    /// <summary>Queues work and returns a task for its result. The task faults if the work throws.</summary>
    public Task<T> Run<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool queued = Post(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        if (!queued) tcs.SetCanceled();
        return tcs.Task;
    }

    /// <summary>Waits until everything queued so far has finished (or the timeout passes).</summary>
    public bool Drain(TimeSpan timeout)
    {
        try { return Run(() => true).Wait(timeout); }
        catch (AggregateException) { return false; }
    }

    private void Loop()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            try { work(); }
            catch (Exception ex) { Log.Warn("A queued playback operation failed", ex); }
        }
    }

    /// <summary>Lets queued work finish (up to the timeout), then stops the thread.</summary>
    public void Dispose() => Dispose(TimeSpan.FromSeconds(3));

    public void Dispose(TimeSpan timeout)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _queue.CompleteAdding();
        _thread.Join(timeout);
    }
}

/// <summary>
/// Orders operations on a replaceable native player. Every operation is bound to the player that was current when it
/// was requested; if that player has since been replaced or detached, the operation is silently dropped, so work for an
/// old player can never touch a new one. Teardown of an old player is queued behind all of its pending operations.
/// </summary>
public sealed class PlayerCommandQueue<TPlayer> : IDisposable where TPlayer : class
{
    private readonly SerialWorker _worker;
    private TPlayer? _current;
    private int _generation;

    public PlayerCommandQueue(string name) => _worker = new SerialWorker(name);

    public TPlayer? Current => Volatile.Read(ref _current);

    public void Attach(TPlayer player)
    {
        Interlocked.Increment(ref _generation);
        Volatile.Write(ref _current, player);
    }

    /// <summary>Stops routing operations to the current player and returns it (null when there was none).</summary>
    public TPlayer? Detach()
    {
        Interlocked.Increment(ref _generation);
        return Interlocked.Exchange(ref _current, null);
    }

    /// <summary>Queues an operation for the current player. Returns false when there is no player.</summary>
    public bool Post(Action<TPlayer> operation)
    {
        var player = Current;
        if (player == null) return false;
        int generation = Volatile.Read(ref _generation);
        return _worker.Post(() =>
        {
            if (generation != Volatile.Read(ref _generation) || !ReferenceEquals(player, Current)) return;   // the player was replaced in the meantime
            operation(player);
        });
    }

    /// <summary>Queues an operation and returns its result; yields <paramref name="fallback"/> when it was dropped.</summary>
    public Task<T> Run<T>(Func<TPlayer, T> operation, T fallback)
    {
        var player = Current;
        if (player == null) return Task.FromResult(fallback);
        int generation = Volatile.Read(ref _generation);
        return _worker.Run(() => generation != Volatile.Read(ref _generation) || !ReferenceEquals(player, Current) ? fallback : operation(player));
    }

    /// <summary>Queues cleanup of a detached player after every operation already queued for it.</summary>
    public void Teardown(TPlayer oldPlayer, Action<TPlayer> cleanup)
        => _worker.Post(() => cleanup(oldPlayer));

    public bool Drain(TimeSpan timeout) => _worker.Drain(timeout);

    public void Dispose() => _worker.Dispose();
}
