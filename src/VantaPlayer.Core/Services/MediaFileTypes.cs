namespace VantaPlayer.Core.Services;

/// <summary>Known file extensions. Support still depends on what the bundled LibVLC can decode.</summary>
public static class MediaFileTypes
{
    public static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".mpeg", ".mpg", ".m4v",
        ".ts", ".mts", ".m2ts", ".3gp", ".vob", ".ogv", ".divx", ".asf"
    };

    public static readonly HashSet<string> SubtitleExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".ass", ".ssa", ".vtt", ".sub", ".idx", ".smi"
    };

    public static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mka", ".aac", ".ac3", ".eac3", ".dts", ".mp3", ".flac", ".wav", ".ogg", ".opus", ".m4a"
    };

    public static bool IsVideo(string path) => VideoExtensions.Contains(Path.GetExtension(path));
    public static bool IsSubtitle(string path) => SubtitleExtensions.Contains(Path.GetExtension(path));
    public static bool IsAudio(string path) => AudioExtensions.Contains(Path.GetExtension(path));

    public static string VideoDialogFilter =>
        "Video files|" + string.Join(";", VideoExtensions.Select(e => "*" + e)) + "|All files|*.*";

    public static string SubtitleDialogFilter =>
        "Subtitle files|" + string.Join(";", SubtitleExtensions.Select(e => "*" + e)) + "|All files|*.*";

    public static string AudioDialogFilter =>
        "Audio files|" + string.Join(";", AudioExtensions.Select(e => "*" + e)) + "|All files|*.*";
}
