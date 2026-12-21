using System.Globalization;
using System.Text.RegularExpressions;

namespace VantaPlayer.Core.Services;

public static class PlaybackSpeeds
{
    public const float Min = 0.25f;
    public const float Max = 4.0f;

    public static readonly float[] Presets = { 0.25f, 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 1.75f, 2.0f, 2.5f, 3.0f, 4.0f };
    public static readonly float[] HoldPresets = { 1.25f, 1.5f, 1.75f, 2.0f, 2.5f, 3.0f };

    public static float Clamp(float speed) => Math.Clamp((float)Math.Round(speed, 2), Min, Max);

    public static float Next(float current)
    {
        foreach (var p in Presets) if (p > current + 0.001f) return p;
        return Presets[^1];
    }

    public static float Previous(float current)
    {
        for (int i = Presets.Length - 1; i >= 0; i--) if (Presets[i] < current - 0.001f) return Presets[i];
        return Presets[0];
    }

    public static string Format(float speed) => speed.ToString("0.##", CultureInfo.InvariantCulture) + "x";
}

/// <summary>
/// Remembers the speed to restore after a press-and-hold boost.
/// The UI layer drives it; keeping it as plain logic makes the "never stuck" guarantee testable.
/// </summary>
public sealed class HoldSpeedState
{
    private float? _saved;

    public bool IsActive => _saved.HasValue;

    /// <summary>Starts a boost. Returns the speed to apply. Calling it twice keeps the first saved speed.</summary>
    public float Activate(float currentSpeed, float holdSpeed)
    {
        _saved ??= currentSpeed;
        return holdSpeed;
    }

    /// <summary>Ends a boost. Returns the speed to restore, or null when no boost was active.</summary>
    public float? Release()
    {
        var s = _saved;
        _saved = null;
        return s;
    }
}

public static class TrackCycler
{
    /// <summary>Cycles real tracks and then "off": English -> Hindi -> Off -> English.</summary>
    public static int Next(IReadOnlyList<int> trackIds, int currentId, int offId = -1)
    {
        var seq = BuildSequence(trackIds, offId);
        int idx = seq.IndexOf(currentId);
        return seq[(idx + 1) % seq.Count];
    }

    public static int Previous(IReadOnlyList<int> trackIds, int currentId, int offId = -1)
    {
        var seq = BuildSequence(trackIds, offId);
        int idx = seq.IndexOf(currentId);
        if (idx < 0) return seq[^1];
        return seq[(idx - 1 + seq.Count) % seq.Count];
    }

    private static List<int> BuildSequence(IReadOnlyList<int> trackIds, int offId)
    {
        var seq = trackIds.Where(t => t != offId).ToList();
        seq.Add(offId);
        return seq;
    }
}

public static class TrackNameFormatter
{
    private static readonly Regex Prefix = new(@"^\s*Track\s*\d+\s*-\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Brackets = new(@"\[(.*?)\]", RegexOptions.Compiled);

    /// <summary>Turns LibVLC names such as "Track 1 - [English]" into "English".</summary>
    public static string Friendly(string? raw, int ordinal, string kind)
    {
        if (string.IsNullOrWhiteSpace(raw)) return $"{kind} {ordinal}";
        var s = raw.Trim();
        if (s.Equals("Disable", StringComparison.OrdinalIgnoreCase)) return "Off";
        var stripped = Prefix.Replace(s, "");
        stripped = Brackets.Replace(stripped, "$1").Trim();
        if (stripped.Length == 0) return $"{kind} {ordinal}";
        if (Regex.IsMatch(s, @"^\s*Track\s*\d+\s*$", RegexOptions.IgnoreCase)) return $"{kind} {ordinal}";
        return stripped;
    }
}

public static class ResumePolicy
{
    /// <summary>Where playback should start for a video with saved progress.</summary>
    public static long ResolveStart(long positionMs, long durationMs, bool resumeEnabled, int completedPercent)
    {
        if (!resumeEnabled) return 0;
        if (positionMs < 5000) return 0;
        if (durationMs > 0)
        {
            if (IsCompleted(positionMs, durationMs, completedPercent)) return 0;
            if (durationMs - positionMs < 10000) return 0;
        }
        return positionMs;
    }

    public static bool IsCompleted(long positionMs, long durationMs, int completedPercent)
        => durationMs > 0 && positionMs >= durationMs * (completedPercent / 100.0);
}

public static class TimeFormat
{
    public static string Format(long ms)
    {
        if (ms < 0) ms = 0;
        var t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes}:{t.Seconds:00}";
    }

    public static string FormatDelay(int ms) => (ms > 0 ? "+" : "") + ms.ToString(CultureInfo.InvariantCulture) + " ms";
}

public static class FriendlyErrors
{
    public const string NotFound = "This video can't be found. It may have been moved, renamed or deleted.";
    public const string NoAccess = "Aven Video Player doesn't have permission to open this file.";
    public const string CantPlay = "This video couldn't be played. The file may be damaged, protected, or use a format that isn't supported.";
    public const string EngineMissing = "The playback engine couldn't start. Please reinstall Aven Video Player.";

    public static string ForOpen(string path, Exception? ex = null)
    {
        if (!File.Exists(path)) return NotFound;
        if (ex is UnauthorizedAccessException) return NoAccess;
        return CantPlay;
    }
}
