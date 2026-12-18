namespace VantaPlayer.Core.Services;

/// <summary>
/// "Latest request wins" for asynchronous media loads. Call <see cref="Begin"/> the moment a new request starts;
/// every older request then reports <see cref="IsCurrent"/> == false and must stop without touching the UI or engine.
/// </summary>
public sealed class LoadSequencer
{
    private int _current;

    /// <summary>Starts a new request and invalidates all earlier ones.</summary>
    public int Begin() => Interlocked.Increment(ref _current);

    /// <summary>Invalidates all pending requests without starting a new one (e.g. when leaving the player).</summary>
    public void Invalidate() => Interlocked.Increment(ref _current);

    public bool IsCurrent(int token) => Volatile.Read(ref _current) == token;
}
