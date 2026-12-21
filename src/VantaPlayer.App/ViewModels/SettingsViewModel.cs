using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Input;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Services;
using VantaPlayer.Data;
using VantaPlayer.Desktop.Controls;
using VantaPlayer.Desktop.Services;
using VantaPlayer.Playback;

namespace VantaPlayer.Desktop.ViewModels;

public sealed record Option<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public sealed class ShortcutRow : ViewModelBase
{
    private string _gestureText = "";
    private bool _isCapturing;
    private string _message = "";

    public ShortcutRow(ShortcutAction action)
    {
        Action = action;
        Label = ShortcutCatalog.Label(action);
        Category = ShortcutCatalog.Category(action);
    }

    public ShortcutAction Action { get; }
    public string Label { get; }
    public string Category { get; }
    public string GestureText { get => _gestureText; set => Set(ref _gestureText, value); }
    public bool IsCapturing { get => _isCapturing; set => Set(ref _isCapturing, value); }
    public string Message { get => _message; set => Set(ref _message, value); }
}

public sealed class SettingsViewModel : ViewModelBase
{
    private readonly SettingsService _service;
    private readonly LibraryRepository _library;
    private readonly DialogService _dialogs;
    private readonly Navigator _nav;
    private readonly PlayerViewModel _player;
    private readonly VlcEngine _engine;
    private readonly SqliteDatabase _db;
    private string _category = "Playback";
    private ShortcutRow? _capturing;

    public SettingsViewModel(SettingsService service, LibraryRepository library, DialogService dialogs,
                             Navigator nav, PlayerViewModel player, VlcEngine engine, SqliteDatabase db)
    {
        _service = service;
        _library = library;
        _dialogs = dialogs;
        _nav = nav;
        _player = player;
        _engine = engine;
        _db = db;

        BackCommand = new RelayCommand(GoBack);
        SetAccentCommand = new RelayCommand(p => { if (p is string hex) AccentColor = hex; });
        SetSubtitleColorCommand = new RelayCommand(p => { if (p is string hex) SubtitleColor = hex; });
        SetOutlineColorCommand = new RelayCommand(p => { if (p is string hex) SubtitleOutlineColor = hex; });
        OpenDataFolderCommand = new RelayCommand(() => OpenFolder(AppPaths.DataDir));
        OpenLogFolderCommand = new RelayCommand(() => OpenFolder(AppPaths.LogDir));
        ClearCacheCommand = new AsyncRelayCommand(ClearCacheAsync);
        ClearHistoryCommand = new AsyncRelayCommand(ClearHistoryAsync);
        OpenDefaultAppsCommand = new RelayCommand(OpenDefaultApps);
        OpenLicensesCommand = new RelayCommand(OpenLicenses);
        ResetShortcutsCommand = new RelayCommand(ResetShortcuts);
        ChangeShortcutCommand = new RelayCommand(p => { if (p is ShortcutRow r) BeginCapture(r); });
        ResetShortcutCommand = new RelayCommand(p => { if (p is ShortcutRow r) ResetShortcut(r); });

        foreach (var a in ShortcutCatalog.All)
            Shortcuts.Add(new ShortcutRow(a) { GestureText = _service.Shortcuts.GetGesture(a).ToDisplayString() });

        LanguageOptions.Add(new("", "Automatic"));
        foreach (var l in Languages) LanguageOptions.Add(new(l, l));
        SubtitleLanguageOptions.Add(new("", "Automatic"));
        SubtitleLanguageOptions.Add(new("Off", "Off by default"));
        foreach (var l in Languages) SubtitleLanguageOptions.Add(new(l, l));

        AudioDevices.Add(new("", "System default"));
        EqualizerPresets.Add(new(-1, "Off"));
    }

    private AppSettings S => _service.Current;

    private static readonly string[] Languages =
    {
        "English", "Hindi", "Japanese", "Korean", "Spanish", "French", "German", "Italian", "Portuguese",
        "Russian", "Chinese", "Arabic", "Turkish", "Thai", "Indonesian", "Tamil", "Telugu", "Bengali"
    };

    // ============================================================ helpers

    private void Put<T>(T current, T value, Action<T> assign, [CallerMemberName] string? name = null, Action? after = null)
    {
        if (EqualityComparer<T>.Default.Equals(current, value)) return;
        assign(value);
        OnPropertyChanged(name);
        after?.Invoke();
        _service.NotifyChanged();
    }

    // ============================================================ navigation

    public ICommand BackCommand { get; }
    public ICommand SetAccentCommand { get; }
    public ICommand SetSubtitleColorCommand { get; }
    public ICommand SetOutlineColorCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand OpenLogFolderCommand { get; }
    public ICommand ClearCacheCommand { get; }
    public ICommand ClearHistoryCommand { get; }
    public ICommand OpenDefaultAppsCommand { get; }
    public ICommand OpenLicensesCommand { get; }
    public ICommand ResetShortcutsCommand { get; }
    public ICommand ChangeShortcutCommand { get; }
    public ICommand ResetShortcutCommand { get; }

    public string Category { get => _category; set => Set(ref _category, value); }

    private void GoBack() => _nav.GoTo(_nav.Previous == Screen.Player && _player.HasMedia ? Screen.Player : Screen.Home);

    /// <summary>Called when the Settings screen opens: fills lists that need the playback engine.</summary>
    public async void OnShown()
    {
        try
        {
            if (!_engine.IsInitialized) await _engine.InitializeAsync(EngineConfig.FromSettings(S));
            if (!_engine.IsInitialized) return;

            if (AudioDevices.Count <= 1)
                foreach (var d in _engine.GetAudioDevices()) AudioDevices.Add(new(d.Id, d.Name));
            if (EqualizerPresets.Count <= 1)
            {
                var names = VlcEngine.EqualizerPresetNames();
                for (int i = 0; i < names.Count; i++) EqualizerPresets.Add(new(i, names[i]));
            }
            OnPropertyChanged(nameof(AudioDeviceId));
            OnPropertyChanged(nameof(EqualizerPreset));
        }
        catch (Exception ex)
        {
            Log.Warn("Preparing settings lists failed", ex);
        }
    }

    // ============================================================ option lists

    public ObservableCollection<Option<string>> LanguageOptions { get; } = new();
    public ObservableCollection<Option<string>> SubtitleLanguageOptions { get; } = new();
    public ObservableCollection<Option<string>> AudioDevices { get; } = new();
    public ObservableCollection<Option<int>> EqualizerPresets { get; } = new();
    public ObservableCollection<ShortcutRow> Shortcuts { get; } = new();

    public IReadOnlyList<Option<DecodingMode>> DecodingOptions { get; } = new Option<DecodingMode>[]
    {
        new(DecodingMode.Auto, "Automatic (recommended)"),
        new(DecodingMode.HardwareD3D11, "Hardware - D3D11"),
        new(DecodingMode.HardwareDxva2, "Hardware - DXVA2"),
        new(DecodingMode.Software, "Software (CPU)")
    };

    public IReadOnlyList<Option<DisplayMode>> DisplayModeOptions { get; } = new Option<DisplayMode>[]
    {
        new(DisplayMode.Fit, "Fit"),
        new(DisplayMode.Fill, "Fill / Crop"),
        new(DisplayMode.Stretch, "Stretch"),
        new(DisplayMode.Original, "Original size")
    };

    public IReadOnlyList<Option<AnimationLevel>> AnimationOptions { get; } = new Option<AnimationLevel>[]
    {
        new(AnimationLevel.Full, "Full"),
        new(AnimationLevel.Reduced, "Reduced"),
        new(AnimationLevel.Off, "Off")
    };

    public IReadOnlyList<Option<ControlSize>> ControlSizeOptions { get; } = new Option<ControlSize>[]
    {
        new(ControlSize.Comfortable, "Comfortable"),
        new(ControlSize.Compact, "Compact")
    };

    public IReadOnlyList<Option<int>> OutlineOptions { get; } = new Option<int>[]
    {
        new(0, "None"), new(1, "Thin"), new(2, "Normal"), new(3, "Thick")
    };

    public IReadOnlyList<Option<double>> DefaultSpeedOptions { get; } = PlaybackSpeeds.Presets
        .Select(p => new Option<double>(p, PlaybackSpeeds.Format(p))).ToArray();

    public IReadOnlyList<string> AccentSwatches { get; } = new[]
    {
        "#D8DCE6", "#9CC5FF", "#A8E6CF", "#F4A6B8", "#F2C879", "#C3B1FF", "#FFFFFF"
    };

    public IReadOnlyList<string> SubtitleColorSwatches { get; } = new[]
    {
        "#FFFFFF", "#FFE066", "#7CE7FF", "#B6FF9A", "#FFB3C7"
    };

    public IReadOnlyList<string> OutlineColorSwatches { get; } = new[]
    {
        "#000000", "#1A1A1A", "#303030", "#10223F", "#3B1020"
    };

    // ============================================================ Playback

    public double DefaultSpeed { get => S.DefaultSpeed; set => Put(S.DefaultSpeed, value, v => S.DefaultSpeed = v); }
    public bool AutoPlayNext { get => S.AutoPlayNext; set => Put(S.AutoPlayNext, value, v => S.AutoPlayNext = v); }
    public bool ResumePlayback { get => S.ResumePlayback; set => Put(S.ResumePlayback, value, v => S.ResumePlayback = v); }
    public int CompletedThresholdPercent { get => S.CompletedThresholdPercent; set => Put(S.CompletedThresholdPercent, value, v => S.CompletedThresholdPercent = v); }
    public DisplayMode DefaultDisplayMode { get => S.DefaultDisplayMode; set => Put(S.DefaultDisplayMode, value, v => S.DefaultDisplayMode = v); }
    public int DefaultVolume { get => S.DefaultVolume; set => Put(S.DefaultVolume, value, v => S.DefaultVolume = v); }
    public bool RememberVolume { get => S.RememberVolume; set => Put(S.RememberVolume, value, v => S.RememberVolume = v); }
    public DecodingMode Decoding { get => S.Decoding; set => Put(S.Decoding, value, v => S.Decoding = v); }
    public bool QueueFolderSiblings { get => S.QueueFolderSiblings; set => Put(S.QueueFolderSiblings, value, v => S.QueueFolderSiblings = v); }
    public bool ScanSubfolders { get => S.ScanSubfolders; set => Put(S.ScanSubfolders, value, v => S.ScanSubfolders = v); }
    public bool HoldToSpeedEnabled { get => S.HoldToSpeedEnabled; set => Put(S.HoldToSpeedEnabled, value, v => S.HoldToSpeedEnabled = v); }
    public double HoldSpeed
    {
        get => S.HoldSpeed;
        set => Put(S.HoldSpeed, Math.Round(Math.Clamp(value, 1.1, 4.0), 2), v => S.HoldSpeed = v, after: () => OnPropertyChanged(nameof(HoldSpeedText)));
    }
    public string HoldSpeedText => PlaybackSpeeds.Format((float)S.HoldSpeed);
    public int HoldThresholdMs
    {
        get => S.HoldThresholdMs;
        set => Put(S.HoldThresholdMs, value, v => S.HoldThresholdMs = v, after: () => OnPropertyChanged(nameof(HoldThresholdText)));
    }
    public string HoldThresholdText => S.HoldThresholdMs + " ms";

    // ============================================================ Subtitles

    public string PreferredSubtitleLanguage { get => S.PreferredSubtitleLanguage; set => Put(S.PreferredSubtitleLanguage, value ?? "", v => S.PreferredSubtitleLanguage = v); }
    public bool AutoLoadExternalSubtitles { get => S.AutoLoadExternalSubtitles; set => Put(S.AutoLoadExternalSubtitles, value, v => S.AutoLoadExternalSubtitles = v); }
    public int SubtitleSizePercent
    {
        get => S.SubtitleSizePercent;
        set => Put(S.SubtitleSizePercent, value, v => S.SubtitleSizePercent = v, after: PreviewChanged);
    }
    public string SubtitleSizeText => S.SubtitleSizePercent + "%";
    public string SubtitleFont { get => S.SubtitleFont; set => Put(S.SubtitleFont, value ?? "", v => S.SubtitleFont = v); }
    public string SubtitleColor { get => S.SubtitleColor; set => Put(S.SubtitleColor, value, v => S.SubtitleColor = v, after: PreviewChanged); }
    public string SubtitleOutlineColor { get => S.SubtitleOutlineColor; set => Put(S.SubtitleOutlineColor, value, v => S.SubtitleOutlineColor = v, after: PreviewChanged); }
    public int SubtitleOutlineThickness { get => S.SubtitleOutlineThickness; set => Put(S.SubtitleOutlineThickness, value, v => S.SubtitleOutlineThickness = v); }
    public bool SubtitleShadow { get => S.SubtitleShadow; set => Put(S.SubtitleShadow, value, v => S.SubtitleShadow = v, after: PreviewChanged); }
    public int SubtitleBackgroundOpacity
    {
        get => S.SubtitleBackgroundOpacity;
        set => Put(S.SubtitleBackgroundOpacity, value, v => S.SubtitleBackgroundOpacity = v, after: PreviewChanged);
    }
    public string SubtitleBackgroundText => S.SubtitleBackgroundOpacity + "%";
    public int SubtitleBottomMargin
    {
        get => S.SubtitleBottomMargin;
        set => Put(S.SubtitleBottomMargin, value, v => S.SubtitleBottomMargin = v, after: () => OnPropertyChanged(nameof(SubtitleMarginText)));
    }
    public string SubtitleMarginText => S.SubtitleBottomMargin + " px";
    public int SubtitleDelayMs
    {
        get => S.SubtitleDelayMs;
        set => Put(S.SubtitleDelayMs, value, v => S.SubtitleDelayMs = v, after: () => OnPropertyChanged(nameof(SubtitleDelayText)));
    }
    public string SubtitleDelayText => TimeFormat.FormatDelay(S.SubtitleDelayMs);

    // Preview helpers (the preview box in Settings mimics the chosen style).
    public double PreviewFontSize => 22 * S.SubtitleSizePercent / 100.0;
    public double PreviewBackgroundOpacity => S.SubtitleBackgroundOpacity / 100.0;
    private void PreviewChanged()
    {
        OnPropertyChanged(nameof(PreviewFontSize));
        OnPropertyChanged(nameof(PreviewBackgroundOpacity));
        OnPropertyChanged(nameof(SubtitleSizeText));
        OnPropertyChanged(nameof(SubtitleBackgroundText));
        OnPropertyChanged(nameof(PreviewHasShadow));
    }
    public bool PreviewHasShadow => S.SubtitleShadow;

    // ============================================================ Audio

    public string PreferredAudioLanguage { get => S.PreferredAudioLanguage; set => Put(S.PreferredAudioLanguage, value ?? "", v => S.PreferredAudioLanguage = v); }
    public int AudioDelayMs
    {
        get => S.AudioDelayMs;
        set => Put(S.AudioDelayMs, value, v => S.AudioDelayMs = v, after: () => OnPropertyChanged(nameof(AudioDelayText)));
    }
    public string AudioDelayText => TimeFormat.FormatDelay(S.AudioDelayMs);
    public string AudioDeviceId
    {
        get => S.AudioDeviceId;
        set => Put(S.AudioDeviceId, value ?? "", v => S.AudioDeviceId = v, after: () => _engine.SetAudioDevice(S.AudioDeviceId));
    }
    public int EqualizerPreset { get => S.EqualizerPreset; set => Put(S.EqualizerPreset, value, v => S.EqualizerPreset = v, after: () => _engine.SetEqualizerPreset(S.EqualizerPreset)); }

    // ============================================================ Appearance

    public string AccentColor
    {
        get => S.AccentColor;
        set => Put(S.AccentColor, value, v => S.AccentColor = v, after: () => ThemeService.ApplyAccent(S.AccentColor));
    }
    public AnimationLevel Animations
    {
        get => S.Animations;
        set => Put(S.Animations, value, v => S.Animations = v, after: () => Motion.Level = S.Animations);
    }
    public bool RevealAnywhere { get => S.RevealAnywhere; set => Put(S.RevealAnywhere,value,v=>S.RevealAnywhere=v); }
    public bool SeekPreviews { get => S.SeekPreviews; set => Put(S.SeekPreviews,value,v=>S.SeekPreviews=v); }
    public bool PinMiniPlayer { get => S.PinMiniPlayer; set => Put(S.PinMiniPlayer,value,v=>S.PinMiniPlayer=v); }
    public bool EpisodeNotice { get => S.EpisodeNotice; set => Put(S.EpisodeNotice,value,v=>S.EpisodeNotice=v); }
    public int SeekSeconds { get => S.SeekSeconds; set => Put(S.SeekSeconds,Math.Clamp(value,1,60),v=>S.SeekSeconds=v); }

    public double AutoHideSeconds
    {
        get => S.AutoHideSeconds;
        set => Put(S.AutoHideSeconds, Math.Round(value, 1), v => S.AutoHideSeconds = v, after: () => OnPropertyChanged(nameof(AutoHideText)));
    }
    public string AutoHideText => S.AutoHideSeconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s";
    public ControlSize ControlSizing { get => S.ControlSizing; set => Put(S.ControlSizing, value, v => S.ControlSizing = v); }

    // ============================================================ Keyboard

    public bool IsCapturingShortcut => _capturing != null;

    private void BeginCapture(ShortcutRow row)
    {
        if (_capturing != null) { _capturing.IsCapturing = false; _capturing.Message = ""; }
        _capturing = row;
        row.IsCapturing = true;
        row.Message = "Press the new key combination (Esc to cancel)";
        OnPropertyChanged(nameof(IsCapturingShortcut));
    }

    /// <summary>Called by the view with the key the user pressed while capturing.</summary>
    public void CompleteCapture(Gesture? gesture, bool cancelled)
    {
        var row = _capturing;
        if (row == null) return;
        if (cancelled || gesture == null)
        {
            EndCapture(row, "");
            return;
        }
        if (_service.Shortcuts.TrySet(row.Action, gesture.Value, out var conflict))
        {
            row.GestureText = gesture.Value.ToDisplayString();
            _service.SaveShortcuts();
            EndCapture(row, "");
        }
        else
        {
            row.Message = "Already used by \"" + ShortcutCatalog.Label(conflict!.Value) + "\". Try another key.";
        }
    }

    private void EndCapture(ShortcutRow row, string message)
    {
        row.IsCapturing = false;
        row.Message = message;
        _capturing = null;
        OnPropertyChanged(nameof(IsCapturingShortcut));
    }

    private void ResetShortcut(ShortcutRow row)
    {
        _service.Shortcuts.Reset(row.Action);
        row.GestureText = _service.Shortcuts.GetGesture(row.Action).ToDisplayString();
        row.Message = "";
        _service.SaveShortcuts();
    }

    private void ResetShortcuts()
    {
        _service.ResetShortcuts();
        foreach (var r in Shortcuts)
        {
            r.GestureText = _service.Shortcuts.GetGesture(r.Action).ToDisplayString();
            r.Message = "";
            r.IsCapturing = false;
        }
        _capturing = null;
        OnPropertyChanged(nameof(IsCapturingShortcut));
    }

    // ============================================================ Application

    public string VersionText
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "5.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public string DataFolderText => AppPaths.DataDir;
    public string? DatabaseNotice => _db.Warning;

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Warn("Opening folder failed", ex); }
    }

    private async Task ClearCacheAsync()
    {
        bool ok = await _dialogs.ConfirmAsync("Clear cache?", "Temporary files will be removed. Your library, history and settings are kept.", "Clear");
        if (!ok) return;
        await Task.Run(() =>
        {
            try
            {
                if (Directory.Exists(AppPaths.CacheDir))
                    foreach (var f in Directory.EnumerateFileSystemEntries(AppPaths.CacheDir))
                    {
                        try { if (Directory.Exists(f)) Directory.Delete(f, true); else File.Delete(f); } catch { }
                    }
            }
            catch (Exception ex) { Log.Warn("Clearing cache failed", ex); }
        });
        _dialogs.ShowToast("Cache cleared");
    }

    private async Task ClearHistoryAsync()
    {
        bool ok = await _dialogs.ConfirmAsync("Clear playback history?",
            "Aven Video Player will forget what you watched and where you stopped. Your video files are never deleted. Favourites and playlists are kept.", "Clear history");
        if (!ok) return;
        await Task.Run(() => _library.ClearHistory());
        _dialogs.ShowToast("Playback history cleared");
    }

    private static void OpenDefaultApps()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn("Opening default apps failed", ex); }
    }

    private static void OpenLicenses()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-LICENSES.md");
            if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Warn("Opening licenses failed", ex); }
    }
}
