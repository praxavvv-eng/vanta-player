namespace VantaPlayer.Core.Services;

/// <summary>Serialize writes, dropping superseded work per file. Shutdown waits behind an in-flight write.</summary>
public sealed class OrderedProgress
{
    private readonly object _writer = new();
    private readonly Dictionary<string, Action> _latest = new(StringComparer.OrdinalIgnoreCase);

    public void Flush()
    {
        lock (_writer)
        {
            Action[] pending;
            lock (_latest) { pending = _latest.Values.ToArray(); _latest.Clear(); }
            foreach (var save in pending) save();
        }
    }

    public void Submit(string path, Action save, bool synchronous = false)
    {
        lock (_latest) _latest[path] = save;
        void Run()
        {
            lock (_writer)
            {
                lock (_latest)
                {
                    if (!_latest.TryGetValue(path, out var current) || current != save) return;
                    _latest.Remove(path);
                }
                save();
            }
        }
        if (synchronous) Run(); else _ = Task.Run(Run);
    }
}
