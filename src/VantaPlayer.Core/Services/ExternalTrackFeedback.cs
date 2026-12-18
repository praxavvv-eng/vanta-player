namespace VantaPlayer.Core.Services;

/// <summary>Honest user messages for loading an external subtitle or audio file: success is only reported when it really worked.</summary>
public static class ExternalTrackFeedback
{
    public static string Subtitle(string path, bool fileExists, bool engineAddedIt)
    {
        if (!fileExists) return "That subtitle file can't be found";
        if (!MediaFileTypes.IsSubtitle(path)) return "That file isn't a supported subtitle format";
        return engineAddedIt ? "Subtitle loaded: " + Path.GetFileName(path) : "Couldn't load that subtitle file";
    }

    public static string Audio(string path, bool fileExists, bool engineAddedIt)
    {
        if (!fileExists) return "That audio file can't be found";
        if (!MediaFileTypes.IsAudio(path)) return "That file isn't a supported audio format";
        return engineAddedIt ? "Audio loaded: " + Path.GetFileName(path) : "Couldn't load that audio file";
    }

    /// <summary>True when the file can be handed to the engine at all.</summary>
    public static bool CanAttemptSubtitle(string path, bool fileExists) => fileExists && MediaFileTypes.IsSubtitle(path);
    public static bool CanAttemptAudio(string path, bool fileExists) => fileExists && MediaFileTypes.IsAudio(path);
}
