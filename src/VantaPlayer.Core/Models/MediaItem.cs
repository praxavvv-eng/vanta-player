using VantaPlayer.Core.Mvvm;

namespace VantaPlayer.Core.Models;

/// <summary>A video known to the library (opened before, or found in a scanned folder).</summary>
public sealed class MediaItem : ObservableObject
{
    private bool _isFavorite;
    private bool _isMissing;

    public long Id { get; set; }
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public long DurationMs { get; set; }
    public long PositionMs { get; set; }
    public DateTime? LastPlayedUtc { get; set; }
    public int PlayCount { get; set; }
    public bool IsCompleted { get; set; }
    public DateTime AddedUtc { get; set; }
    public MediaKind Kind { get; set; } = MediaKind.Video;
    public bool IsAudio => Kind == MediaKind.Audio;

    public bool IsFavorite
    {
        get => _isFavorite;
        set => Set(ref _isFavorite, value);
    }

    /// <summary>True when the file can no longer be found on disk (set lazily by the Home screen).</summary>
    public bool IsMissing
    {
        get => _isMissing;
        set => Set(ref _isMissing, value);
    }

    public string FolderName
    {
        get
        {
            try { return System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path) ?? "") ?? ""; }
            catch { return ""; }
        }
    }

    /// <summary>0..1 watched fraction, used by the thin progress bar on cards.</summary>
    public double Progress => DurationMs > 0 && !IsCompleted ? Math.Clamp((double)PositionMs / DurationMs, 0, 1) : (IsCompleted ? 1 : 0);

    public bool HasProgress => DurationMs > 0 && PositionMs > 5000 && !IsCompleted;

    // Preserve the distinguishing episode number when the end of a long name is trimmed.
    public string CardTitle
    {
        get
        {
            if (Title.Length <= 20 || !Services.EpisodeParser.TryParse(Path, out int season, out int episode))
                return Title;
            string prefix = season > 0 ? $"S{season:00}E{episode:00}" : $"E{episode:00}";
            return Title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? Title : $"{prefix}  {Title}";
        }
    }

    public string WatchTime => HasProgress
        ? Services.TimeFormat.Format(PositionMs) + " / " + Services.TimeFormat.Format(DurationMs)
        : Subtitle;

    public string Subtitle
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(FolderName)) parts.Add(FolderName);
            if (LastPlayedUtc.HasValue) parts.Add(RelativeTime(LastPlayedUtc.Value));
            return string.Join("  \u2022  ", parts);
        }
    }

    public static string RelativeTime(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 1) return "Just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} h ago";
        if (span.TotalDays < 2) return "Yesterday";
        if (span.TotalDays < 30) return $"{(int)span.TotalDays} days ago";
        return utc.ToLocalTime().ToString("d MMM yyyy");
    }
}

public sealed class PlaylistInfo
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int ItemCount { get; set; }
    public string CountText => ItemCount == 1 ? "1 video" : $"{ItemCount} videos";
}

/// <summary>An audio or subtitle track exposed by the playback engine.</summary>
public sealed class TrackInfo : ObservableObject
{
    private bool _isSelected;

    public TrackInfo(int id, string name, bool isOff = false)
    {
        Id = id;
        Name = name;
        IsOff = isOff;
    }

    public int Id { get; }
    public string Name { get; }
    public bool IsOff { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
