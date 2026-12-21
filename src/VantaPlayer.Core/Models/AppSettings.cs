namespace VantaPlayer.Core.Models;

/// <summary>All persisted user settings. Serialized as one JSON document in SQLite.</summary>
public sealed class AppSettings
{
    // ---- Playback ----
    public double DefaultSpeed { get; set; } = 1.0;
    public bool AutoPlayNext { get; set; } = true;
    public bool ResumePlayback { get; set; } = true;
    /// <summary>A video past this percentage counts as watched and restarts from the beginning.</summary>
    public int CompletedThresholdPercent { get; set; } = 95;
    public DisplayMode DefaultDisplayMode { get; set; } = DisplayMode.Fit;
    public int DefaultVolume { get; set; } = 80;
    public bool RememberVolume { get; set; } = true;
    public DecodingMode Decoding { get; set; } = DecodingMode.Auto;
    public bool QueueFolderSiblings { get; set; } = true;
    public bool ScanSubfolders { get; set; } = true;

    // ---- Hold to speed ----
    public bool HoldToSpeedEnabled { get; set; } = true;
    public bool RevealAnywhere { get; set; } = true;
    public int PointerDefaultsVersion { get; set; }
    public bool SeekPreviews { get; set; } = true;
    public bool PinMiniPlayer { get; set; } = true;
    public bool EpisodeNotice { get; set; } = true;
    public int SeekSeconds { get; set; } = 5;
    public double HoldSpeed { get; set; } = 2.0;
    public int HoldThresholdMs { get; set; } = 220;

    // ---- Subtitles ----
    /// <summary>"" = automatic, "Off" = no subtitles, otherwise a language name such as "English".</summary>
    public string PreferredSubtitleLanguage { get; set; } = "";
    public bool AutoLoadExternalSubtitles { get; set; } = true;
    public int SubtitleSizePercent { get; set; } = 100;
    public string SubtitleFont { get; set; } = "";
    public string SubtitleColor { get; set; } = "#FFFFFF";
    public string SubtitleOutlineColor { get; set; } = "#000000";
    /// <summary>0 = none, 1 = thin, 2 = normal, 3 = thick.</summary>
    public int SubtitleOutlineThickness { get; set; } = 2;
    public bool SubtitleShadow { get; set; } = true;
    public int SubtitleBackgroundOpacity { get; set; } = 0;
    /// <summary>Extra distance (pixels) between the subtitles and the bottom of the video.</summary>
    public int SubtitleBottomMargin { get; set; } = 0;
    public int SubtitleDelayMs { get; set; } = 0;

    // ---- Audio ----
    public string PreferredAudioLanguage { get; set; } = "";
    public int AudioDelayMs { get; set; } = 0;
    public string AudioDeviceId { get; set; } = "";
    /// <summary>-1 = equalizer off, otherwise a LibVLC preset index.</summary>
    public int EqualizerPreset { get; set; } = -1;

    // ---- Appearance ----
    public string AccentColor { get; set; } = "#D8DCE6";
    public AnimationLevel Animations { get; set; } = AnimationLevel.Full;
    public double AutoHideSeconds { get; set; } = 2.0;
    public ControlSize ControlSizing { get; set; } = ControlSize.Comfortable;
    public bool ShowRemainingTime { get; set; } = false;

    // ---- Keyboard (only user overrides are stored: action name -> gesture) ----
    public Dictionary<string, string> Shortcuts { get; set; } = new();

    // ---- Misc ----
    public string LastFolder { get; set; } = "";
    public string LibrarySort { get; set; } = "Name";
    public int LastVolume { get; set; } = 80;
}
