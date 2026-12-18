namespace VantaPlayer.Core.Services;

/// <summary>The ordered list of videos being played (an episode folder, a playlist or a single file).</summary>
public sealed class PlaybackQueue
{
    private readonly List<string> _items = new();

    public int Index { get; private set; } = -1;
    public int Count => _items.Count;
    public IReadOnlyList<string> Items => _items;
    public string? Current => Index >= 0 && Index < _items.Count ? _items[Index] : null;
    public bool HasNext => Index + 1 < _items.Count;
    public bool HasPrevious => Index > 0;

    public void Set(IEnumerable<string> items, int startIndex)
    {
        _items.Clear();
        _items.AddRange(items);
        Index = _items.Count == 0 ? -1 : Math.Clamp(startIndex, 0, _items.Count - 1);
    }

    public string? MoveNext()
    {
        if (!HasNext) return null;
        Index++;
        return Current;
    }

    public string? MovePrevious()
    {
        if (!HasPrevious) return null;
        Index--;
        return Current;
    }

    /// <summary>Jumps to an entry. Returns the new current item, or null when the index is out of range (nothing changes).</summary>
    public string? MoveTo(int index)
    {
        if (index < 0 || index >= _items.Count) return null;
        Index = index;
        return Current;
    }

    public void Clear()
    {
        _items.Clear();
        Index = -1;
    }
}
