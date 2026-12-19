namespace VantaPlayer.Core.Input;

public enum ShortcutAction
{
    PlayPause, SeekBackSmall, SeekForwardSmall, SeekBackLarge, SeekForwardLarge,
    VolumeUp, VolumeDown, Mute, Fullscreen, ExitFullscreen,
    NextSubtitle, PreviousSubtitle, LoadSubtitle, NextAudio, PreviousAudio,
    SpeedDown, SpeedUp, SpeedReset, NextVideo, PreviousVideo,
    OpenVideo, OpenFolder, OpenSettings,
    FrameStep, Screenshot, ToggleLoop, ToggleInfo, CycleDisplayMode,
    ZoomIn, ZoomOut, ZoomReset,
    SubtitleDelayMinus, SubtitleDelayPlus, AudioDelayMinus, AudioDelayPlus
}

/// <summary>A key plus modifiers. Key names follow WPF's Key enum names ("Left", "Space", "S", "F12"...).</summary>
public readonly record struct Gesture(string Key, bool Ctrl, bool Shift, bool Alt)
{
    public static string NormalizeKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        if (key.Length == 1) return key.ToUpperInvariant();
        return char.ToUpperInvariant(key[0]) + key.Substring(1).ToLowerInvariant();
    }

    public static Gesture Create(string key, bool ctrl = false, bool shift = false, bool alt = false)
        => new(NormalizeKey(key), ctrl, shift, alt);

    /// <summary>Parses text such as "Ctrl+Shift+S". Returns false for empty or invalid text.</summary>
    public static bool TryParse(string? text, out Gesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        bool ctrl = false, shift = false, alt = false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        string? key = null;
        foreach (var raw in parts)
        {
            if (raw.Length == 0) continue;
            switch (raw.ToLowerInvariant())
            {
                case "ctrl":
                case "control": ctrl = true; break;
                case "shift": shift = true; break;
                case "alt": alt = true; break;
                default: key = raw; break;
            }
        }
        if (key == null) return false;
        gesture = Create(key, ctrl, shift, alt);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        parts.Add(Key);
        return string.Join("+", parts);
    }

    /// <summary>Friendlier text for the Settings screen.</summary>
    public string ToDisplayString()
    {
        var key = Key switch
        {
            "Escape" => "Esc",
            "Left" => "\u2190",
            "Right" => "\u2192",
            "Up" => "\u2191",
            "Down" => "\u2193",
            _ => Key
        };
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        parts.Add(key);
        return string.Join(" + ", parts);
    }
}

public static class ShortcutCatalog
{
    private static readonly (ShortcutAction Action, string Label, string Category, string Default)[] Entries =
    {
        (ShortcutAction.PlayPause, "Play / Pause", "Playback", "Space"),
        (ShortcutAction.SeekBackSmall, "Seek back one interval", "Playback", "Left"),
        (ShortcutAction.SeekForwardSmall, "Seek forward one interval", "Playback", "Right"),
        (ShortcutAction.SeekBackLarge, "Seek back 30 seconds", "Playback", "Shift+Left"),
        (ShortcutAction.SeekForwardLarge, "Seek forward 30 seconds", "Playback", "Shift+Right"),
        (ShortcutAction.SpeedDown, "Decrease speed", "Playback", "["),
        (ShortcutAction.SpeedUp, "Increase speed", "Playback", "]"),
        (ShortcutAction.SpeedReset, "Reset speed to 1x", "Playback", "0"),
        (ShortcutAction.NextVideo, "Next video", "Playback", "N"),
        (ShortcutAction.PreviousVideo, "Previous video", "Playback", "P"),
        (ShortcutAction.FrameStep, "Next frame", "Playback", "."),
        (ShortcutAction.ToggleLoop, "Loop current video", "Playback", "L"),
        (ShortcutAction.Screenshot, "Take screenshot", "Playback", "F12"),
        (ShortcutAction.VolumeUp, "Volume up", "Audio", "Up"),
        (ShortcutAction.VolumeDown, "Volume down", "Audio", "Down"),
        (ShortcutAction.Mute, "Mute / Unmute", "Audio", "M"),
        (ShortcutAction.NextAudio, "Next audio track", "Audio", "A"),
        (ShortcutAction.PreviousAudio, "Previous audio track", "Audio", "Shift+A"),
        (ShortcutAction.AudioDelayMinus, "Audio delay -50 ms", "Audio", "J"),
        (ShortcutAction.AudioDelayPlus, "Audio delay +50 ms", "Audio", "K"),
        (ShortcutAction.NextSubtitle, "Next subtitle track", "Subtitles", "S"),
        (ShortcutAction.PreviousSubtitle, "Previous subtitle track", "Subtitles", "Shift+S"),
        (ShortcutAction.LoadSubtitle, "Load subtitle file", "Subtitles", "Ctrl+Shift+S"),
        (ShortcutAction.SubtitleDelayMinus, "Subtitle delay -50 ms", "Subtitles", "G"),
        (ShortcutAction.SubtitleDelayPlus, "Subtitle delay +50 ms", "Subtitles", "H"),
        (ShortcutAction.Fullscreen, "Fullscreen", "Window", "F"),
        (ShortcutAction.ExitFullscreen, "Exit fullscreen", "Window", "Escape"),
        (ShortcutAction.CycleDisplayMode, "Cycle display mode", "Window", "D"),
        (ShortcutAction.ZoomIn, "Zoom in", "Window", "Z"),
        (ShortcutAction.ZoomOut, "Zoom out", "Window", "Shift+Z"),
        (ShortcutAction.ZoomReset, "Reset zoom", "Window", "Ctrl+0"),
        (ShortcutAction.ToggleInfo, "Show video info", "Window", "I"),
        (ShortcutAction.OpenVideo, "Open video", "App", "Ctrl+O"),
        (ShortcutAction.OpenFolder, "Open folder", "App", "Ctrl+Shift+O"),
        (ShortcutAction.OpenSettings, "Open settings", "App", "Ctrl+,"),
    };

    public static IEnumerable<ShortcutAction> All => Entries.Select(e => e.Action);
    public static string Label(ShortcutAction a) => Entries.First(e => e.Action == a).Label;
    public static string Category(ShortcutAction a) => Entries.First(e => e.Action == a).Category;
    public static Gesture Default(ShortcutAction a)
    {
        Gesture.TryParse(Entries.First(e => e.Action == a).Default, out var g);
        return g;
    }
}

/// <summary>Maps gestures to actions, supports user overrides and rejects duplicate assignments.</summary>
public sealed class ShortcutMap
{
    private readonly Dictionary<ShortcutAction, Gesture> _byAction = new();
    private Dictionary<Gesture, ShortcutAction> _lookup = new();

    public static ShortcutMap CreateDefault()
    {
        var map = new ShortcutMap();
        foreach (var a in ShortcutCatalog.All) map._byAction[a] = ShortcutCatalog.Default(a);
        map.Rebuild();
        return map;
    }

    public static ShortcutMap FromOverrides(IDictionary<string, string>? overrides)
    {
        var map = CreateDefault();
        if (overrides == null) return map;
        foreach (var kv in overrides)
        {
            if (!Enum.TryParse<ShortcutAction>(kv.Key, out var action)) continue;
            if (!Gesture.TryParse(kv.Value, out var g)) continue;
            if (map.FindConflict(g, action) != null) continue; // ignore corrupt/duplicate entries
            map._byAction[action] = g;
        }
        map.Rebuild();
        return map;
    }

    public Gesture GetGesture(ShortcutAction action) => _byAction[action];

    public bool TryGetAction(Gesture gesture, out ShortcutAction action) => _lookup.TryGetValue(gesture, out action);

    public ShortcutAction? FindConflict(Gesture gesture, ShortcutAction except)
    {
        foreach (var kv in _byAction)
            if (kv.Key != except && kv.Value == gesture) return kv.Key;
        return null;
    }

    /// <summary>Assigns a gesture. Returns false (and the conflicting action) when it is already used.</summary>
    public bool TrySet(ShortcutAction action, Gesture gesture, out ShortcutAction? conflict)
    {
        conflict = FindConflict(gesture, action);
        if (conflict != null) return false;
        _byAction[action] = gesture;
        Rebuild();
        return true;
    }

    public void Reset(ShortcutAction action)
    {
        _byAction[action] = ShortcutCatalog.Default(action);
        Rebuild();
    }

    public void ResetAll()
    {
        foreach (var a in ShortcutCatalog.All) _byAction[a] = ShortcutCatalog.Default(a);
        Rebuild();
    }

    /// <summary>Only the gestures that differ from the defaults (this is what gets saved).</summary>
    public Dictionary<string, string> ToOverrides()
    {
        var d = new Dictionary<string, string>();
        foreach (var kv in _byAction)
            if (kv.Value != ShortcutCatalog.Default(kv.Key)) d[kv.Key.ToString()] = kv.Value.ToString();
        return d;
    }

    private void Rebuild()
    {
        _lookup = new Dictionary<Gesture, ShortcutAction>();
        foreach (var kv in _byAction) _lookup[kv.Value] = kv.Key;
    }
}
