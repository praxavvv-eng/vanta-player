using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Input;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Services;
using VantaPlayer.Data;
using VantaPlayer.Desktop.Services;
using VantaPlayer.Playback;

namespace VantaPlayer.Desktop.ViewModels;

/// <summary>Everything the player screen shows and does. The view only handles mouse/keyboard plumbing.</summary>
public sealed class PlayerViewModel : ViewModelBase, IDisposable
{
    private readonly VlcEngine _engine;
    private readonly LibraryRepository _library;
    private readonly SettingsService _settings;
    private readonly Navigator _nav;
    private readonly WindowService _window;
    private readonly DialogService _dialogs;

    private readonly PlaybackQueue _queue = new();
    private readonly HoldSpeedState _hold = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(1700) };
    private readonly DispatcherTimer _trackTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer _prefTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private readonly DispatcherTimer _displayTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };

    private MediaItem? _currentItem;
    private readonly LoadSequencer _loads = new();
    private readonly DisplayState _display = new();
    private bool _pendingOpen;
    private bool _firstPlayHandled;
    private bool _wasPlayingBeforeLeave;
    private bool _externalSubsLoaded;
    private bool _pauseAfterRebuild;
    private readonly DispatcherTimer _seekCheck = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private readonly SeekBurst _burst = new();
    public Timeline Timeline { get; } = new();
    public bool CanSeek => DurationMs > 0 && _engine.MediaPlayer?.IsSeekable == true;
    private int _timeQueued;
    private int _viewW, _viewH;
    private bool _disposed;
    private bool _viewAttached;
    private long? _forceStartMs;

    // ---- observable state ----
    private string _title = "";
    private string _queueInfo = "";
    private string? _currentPath;
    private PlaybackState _state = PlaybackState.Idle;
    private bool _isPlaying, _isBusy, _isScrubbing;
    private long _positionMs, _durationMs;
    private string _positionText = "0:00", _durationText = "0:00", _remainingText = "-0:00";
    private bool _showRemaining;
    private int _volume = 80;
    private bool _isMuted;
    private float _speed = 1f;
    private bool _isAudioOnly;
    private bool _isFullscreen;
    private bool _loop, _showInfo, _isFavorite;
    private string _infoText = "";
    private string _toastText = "";
    private bool _toastVisible;
    private bool _holdVisible;
    private string _holdText = "";
    private bool _hasError;
    private string _errorMessage = "";
    private string _activeFlyout = "";
    private int _subtitleDelayMs, _audioDelayMs;
    private string _subtitleSummary = "Off", _audioSummary = "";
    private bool _hasNext, _hasPrevious;

    public PlayerViewModel(VlcEngine engine, LibraryRepository library, SettingsService settings,
                           Navigator nav, WindowService window, DialogService dialogs)
    {
        _engine = engine;
        _library = library;
        _settings = settings;
        _nav = nav;
        _window = window;
        _dialogs = dialogs;

        void SessionUi(Action work)
        {
            int session = _engine.Session, epoch = _reloadEpoch;
            RunOnUi(() =>
            {
                if (!_disposed && session == _engine.Session && epoch == _reloadEpoch &&
                    _engine.CurrentPath == CurrentPath) work();
            });
        }
        _engine.StateChanged += s => SessionUi(() => ApplyState(s));
        _engine.LengthChanged += l => SessionUi(() => ApplyLength(l));
        _engine.EndReached += () =>
        {
            int epoch = _reloadEpoch;
            SessionUi(() => { if (epoch == _reloadEpoch && _engine.State != PlaybackState.Opening) OnEnded(); });
        };
        _engine.ErrorOccurred += m => SessionUi(() => ShowError(m));
        _engine.TracksMayHaveChanged += () => SessionUi(() => { _trackTimer.Stop(); _trackTimer.Start(); });
        _engine.Buffering += pct => SessionUi(() => IsBusy = Timeline.Pending == null && pct < 100f && State != PlaybackState.Paused && State != PlaybackState.Idle);
        _engine.TimeChanged += OnEngineTime;
        _seekCheck.Tick += (_, _) =>
        {
            if (_disposed || Timeline.Pending == null) { _seekCheck.Stop(); return; }
            var pending = Timeline.Pending;
            if (!IsScrubbing && Timeline.Confirm(Timeline.Revision, _engine.TimeMs, Environment.TickCount64))
            {
                _seekCheck.Stop();
                if (Math.Abs(PositionMs - Timeline.Confirmed) > 1000) Toast("Seek adjusted to available position");
                PositionMs = Timeline.Confirmed;
                UpdateTimeTexts();
            }
            else if (pending != null && Timeline.Pending == null)
            {
                _seekCheck.Stop();
                PositionMs = Timeline.Confirmed;
                UpdateTimeTexts();
                Toast("Seek unavailable");
            }
        };

        _saveTimer.Tick += (_, _) => SaveProgress(false);
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); ToastVisible = false; };
        _trackTimer.Tick += (_, _) => { _trackTimer.Stop(); RefreshTracks(); };
        _prefTimer.Tick += (_, _) => { _prefTimer.Stop(); RefreshTracks(); ApplyTrackPreferences(); };
        _displayTimer.Tick += (_, _) => { _displayTimer.Stop(); ApplyDisplay(); };

        _window.FullscreenChanged += on => RunOnUi(() => IsFullscreen = on);
        _nav.Changed += OnScreenChanged;
        _settings.Changed += () =>
        {
            OnPropertyChanged(nameof(ButtonSize));
            OnPropertyChanged(nameof(PlayButtonSize));
            OnPropertyChanged(nameof(IconSize));
            OnPropertyChanged(nameof(PlayIconSize));
        };

        Volume = _settings.Current.RememberVolume ? _settings.Current.LastVolume : _settings.Current.DefaultVolume;
        Speed = (float)_settings.Current.DefaultSpeed;
        _display.SetMode(_settings.Current.DefaultDisplayMode);
        ShowRemaining = _settings.Current.ShowRemainingTime;

        BuildCommands();
    }

    // ================================================================== exposed state

    public VlcEngine Engine => _engine;
    public ObservableCollection<TrackInfo> SubtitleTracks { get; } = new();
    public ObservableCollection<TrackInfo> AudioTracks { get; } = new();
    public IReadOnlyList<float> SpeedPresets => PlaybackSpeeds.Presets;
    public IReadOnlyList<string> AspectPresets => DisplayMath.AspectPresets;
    public IReadOnlyList<string> CropPresets => DisplayMath.CropPresets;

    public string Title { get => _title; private set => Set(ref _title, value); }
    public string QueueInfo { get => _queueInfo; private set => Set(ref _queueInfo, value); }
    public string? CurrentPath { get => _currentPath; private set => Set(ref _currentPath, value); }
    public PlaybackState State { get => _state; private set => Set(ref _state, value); }
    public bool IsPlaying { get => _isPlaying; private set { if (Set(ref _isPlaying, value)) OnPropertyChanged(nameof(PlayPauseIcon)); } }
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }
    public string PlayPauseIcon => IsPlaying ? "Pause" : "Play";
    public bool HasMedia => _queue.Current != null;

    public long PositionMs { get => _positionMs; private set => Set(ref _positionMs, value); }
    public long DurationMs { get => _durationMs; private set => Set(ref _durationMs, value); }
    public string PositionText { get => _positionText; private set => Set(ref _positionText, value); }
    public string DurationText { get => _durationText; private set => Set(ref _durationText, value); }
    public string RemainingText { get => _remainingText; private set => Set(ref _remainingText, value); }
    public bool ShowRemaining { get => _showRemaining; set { if (Set(ref _showRemaining, value)) { _settings.Current.ShowRemainingTime = value; _settings.NotifyChanged(); } } }

    public bool IsScrubbing { get => _isScrubbing; set => Set(ref _isScrubbing, value); }

    public int Volume
    {
        get => _volume;
        set
        {
            value = Math.Clamp(value, 0, 100);
            if (!Set(ref _volume, value)) return;
            _engine.Volume = value;
            if (value > 0 && IsMuted) IsMuted = false;
            _settings.Current.LastVolume = value;
            _settings.NotifyChanged();
            OnPropertyChanged(nameof(VolumeIcon));
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (!Set(ref _isMuted, value)) return;
            _engine.Muted = value;
            OnPropertyChanged(nameof(VolumeIcon));
        }
    }

    public string VolumeIcon => IsMuted || Volume == 0 ? "VolumeMute" : Volume < 50 ? "VolumeLow" : "VolumeHigh";

    public float Speed
    {
        get => _speed;
        private set
        {
            if (!Set(ref _speed, value)) return;
            OnPropertyChanged(nameof(SpeedText));
            OnPropertyChanged(nameof(SpeedSlider));
            OnPropertyChanged(nameof(IsNormalSpeed));
        }
    }
    public string SpeedText => PlaybackSpeeds.Format(Speed);
    public bool IsNormalSpeed => Math.Abs(Speed - 1f) < 0.001f;
    public double SpeedSlider
    {
        get => Speed;
        set => SetSpeed((float)(Math.Round(value / 0.05) * 0.05));
    }

    public DisplayMode DisplayMode => _display.Mode;
    public string DisplayModeText => DisplayMode switch
    {
        DisplayMode.Fit => "Fit",
        DisplayMode.Fill => "Fill / Crop",
        DisplayMode.Stretch => "Stretch",
        _ => "Original size"
    };
    public bool ZoomAvailable => _display.ZoomAvailable;
    public double Zoom => _display.Zoom;
    public string ZoomText => (Zoom * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
    public string AspectPreset => _display.AspectPreset;
    public string CropPreset => _display.CropPreset;
    public int Rotation => _display.Rotation;
    public string RotationText => Rotation + "\u00B0";

    /// <summary>True for standalone audio files: no picture, so video-only controls and operations are unavailable.</summary>
    public bool IsAudioOnly
    {
        get => _isAudioOnly;
        private set { if (Set(ref _isAudioOnly, value)) OnPropertyChanged(nameof(IsVideo)); }
    }
    public bool IsVideo => !IsAudioOnly;

    private void NotifyDisplayChanged()
    {
        OnPropertyChanged(nameof(DisplayMode));
        OnPropertyChanged(nameof(DisplayModeText));
        OnPropertyChanged(nameof(ZoomAvailable));
        OnPropertyChanged(nameof(Zoom));
        OnPropertyChanged(nameof(ZoomText));
        OnPropertyChanged(nameof(AspectPreset));
        OnPropertyChanged(nameof(CropPreset));
        OnPropertyChanged(nameof(Rotation));
        OnPropertyChanged(nameof(RotationText));
    }

    public bool IsFullscreen
    {
        get => _isFullscreen;
        private set { if (Set(ref _isFullscreen, value)) OnPropertyChanged(nameof(FullscreenIcon)); }
    }
    public string FullscreenIcon => IsFullscreen ? "FullscreenExit" : "Fullscreen";

    public bool LoopCurrent { get => _loop; private set => Set(ref _loop, value); }
    public bool ShowInfo { get => _showInfo; private set { if (Set(ref _showInfo, value)) UpdateInfo(); } }
    public bool IsFavorite { get => _isFavorite; private set => Set(ref _isFavorite, value); }
    public string InfoText { get => _infoText; private set => Set(ref _infoText, value); }
    public string ToastText { get => _toastText; private set => Set(ref _toastText, value); }
    public bool ToastVisible { get => _toastVisible; private set => Set(ref _toastVisible, value); }
    public bool HoldIndicatorVisible { get => _holdVisible; private set => Set(ref _holdVisible, value); }
    public string HoldSpeedText { get => _holdText; private set => Set(ref _holdText, value); }
    public bool HasError { get => _hasError; private set => Set(ref _hasError, value); }
    public string ErrorMessage { get => _errorMessage; private set => Set(ref _errorMessage, value); }
    public string ActiveFlyout { get => _activeFlyout; private set => Set(ref _activeFlyout, value); }
    public bool HasNext { get => _hasNext; private set => Set(ref _hasNext, value); }
    public bool HasPrevious { get => _hasPrevious; private set => Set(ref _hasPrevious, value); }
    public string SubtitleSummary { get => _subtitleSummary; private set => Set(ref _subtitleSummary, value); }
    public string AudioSummary { get => _audioSummary; private set => Set(ref _audioSummary, value); }
    public int SubtitleDelayMs { get => _subtitleDelayMs; private set { if (Set(ref _subtitleDelayMs, value)) OnPropertyChanged(nameof(SubtitleDelayText)); } }
    public int AudioDelayMs { get => _audioDelayMs; private set { if (Set(ref _audioDelayMs, value)) OnPropertyChanged(nameof(AudioDelayText)); } }
    public string SubtitleDelayText => TimeFormat.FormatDelay(SubtitleDelayMs);
    public string AudioDelayText => TimeFormat.FormatDelay(AudioDelayMs);
    public bool IsHolding => _hold.IsActive;
    public AppSettings Settings => _settings.Current;

    // Control sizing (Comfortable / Compact)
    public double ButtonSize => _settings.Current.ControlSizing == ControlSize.Compact ? 34 : 40;
    public double PlayButtonSize => _settings.Current.ControlSizing == ControlSize.Compact ? 46 : 54;
    public double IconSize => _settings.Current.ControlSizing == ControlSize.Compact ? 17 : 20;
    public double PlayIconSize => _settings.Current.ControlSizing == ControlSize.Compact ? 22 : 26;

    // ================================================================== commands

    public ICommand TogglePlayCommand { get; private set; } = null!;
    public ICommand SeekBackCommand { get; private set; } = null!;
    public ICommand SeekForwardCommand { get; private set; } = null!;
    public ICommand NextCommand { get; private set; } = null!;
    public ICommand PreviousCommand { get; private set; } = null!;
    public ICommand ToggleMuteCommand { get; private set; } = null!;
    public ICommand ToggleFullscreenCommand { get; private set; } = null!;
    public ICommand BackCommand { get; private set; } = null!;
    public ICommand OpenFlyoutCommand { get; private set; } = null!;
    public ICommand SelectSubtitleCommand { get; private set; } = null!;
    public ICommand SelectAudioCommand { get; private set; } = null!;
    public ICommand LoadSubtitleCommand { get; private set; } = null!;
    public ICommand LoadAudioCommand { get; private set; } = null!;
    public ICommand SetSpeedCommand { get; private set; } = null!;
    public ICommand ResetSpeedCommand { get; private set; } = null!;
    public ICommand SetDisplayModeCommand { get; private set; } = null!;
    public ICommand ZoomInCommand { get; private set; } = null!;
    public ICommand ZoomOutCommand { get; private set; } = null!;
    public ICommand ZoomResetCommand { get; private set; } = null!;
    public ICommand SetAspectCommand { get; private set; } = null!;
    public ICommand SetCropCommand { get; private set; } = null!;
    public ICommand RotateCommand { get; private set; } = null!;
    public ICommand ScreenshotCommand { get; private set; } = null!;
    public ICommand ToggleLoopCommand { get; private set; } = null!;
    public ICommand ToggleInfoCommand { get; private set; } = null!;
    public ICommand FrameStepCommand { get; private set; } = null!;
    public ICommand ToggleFavoriteCommand { get; private set; } = null!;
    public ICommand SubtitleDelayCommand { get; private set; } = null!;
    public ICommand AudioDelayCommand { get; private set; } = null!;
    public ICommand ResetDelaysCommand { get; private set; } = null!;
    public ICommand ToggleRemainingCommand { get; private set; } = null!;
    public ICommand RetryCommand { get; private set; } = null!;
    public ICommand SkipCommand { get; private set; } = null!;

    private void BuildCommands()
    {
        TogglePlayCommand = new RelayCommand(TogglePlay);
        SeekBackCommand = new RelayCommand(() => SeekRelative(-1000L * SeekStep));
        SeekForwardCommand = new RelayCommand(() => SeekRelative(1000L * SeekStep));
        NextCommand = new AsyncRelayCommand(NextAsync, () => HasNext);
        PreviousCommand = new AsyncRelayCommand(PreviousAsync);
        ToggleMuteCommand = new RelayCommand(() => IsMuted = !IsMuted);
        ToggleFullscreenCommand = new RelayCommand(() => _window.ToggleFullscreen());
        BackCommand = new RelayCommand(GoBackToHome);
        OpenFlyoutCommand = new RelayCommand(p => ToggleFlyout(p as string ?? ""));
        SelectSubtitleCommand = new RelayCommand(p => { if (p is TrackInfo t) SelectSubtitle(t.Id, true); });
        SelectAudioCommand = new RelayCommand(p => { if (p is TrackInfo t) SelectAudio(t.Id, true); });
        LoadSubtitleCommand = new RelayCommand(LoadSubtitleFromDialog);
        LoadAudioCommand = new RelayCommand(LoadAudioFromDialog);
        SetSpeedCommand = new RelayCommand(p => { if (TryParseFloat(p, out var f)) SetSpeed(f); });
        ResetSpeedCommand = new RelayCommand(() => SetSpeed(1f));
        SetDisplayModeCommand = new RelayCommand(p => { if (p is string s && Enum.TryParse<DisplayMode>(s, out var m)) SetDisplayMode(m); });
        ZoomInCommand = new RelayCommand(() => ChangeZoom(1.1));
        ZoomOutCommand = new RelayCommand(() => ChangeZoom(1 / 1.1));
        ZoomResetCommand = new RelayCommand(() => { if (!RequireVideo()) return; _display.ResetZoom(); NotifyDisplayChanged(); ApplyDisplay(); });
        SetAspectCommand = new RelayCommand(p => { if (p is string s && RequireVideo()) { _display.SetAspect(s); NotifyDisplayChanged(); ApplyDisplay(); Toast("Aspect ratio: " + s); } });
        SetCropCommand = new RelayCommand(p => { if (p is string s && RequireVideo()) { _display.SetCrop(s); NotifyDisplayChanged(); ApplyDisplay(); Toast("Crop: " + s); } });
        RotateCommand = new RelayCommand(Rotate);
        ScreenshotCommand = new RelayCommand(TakeScreenshot);
        ToggleLoopCommand = new RelayCommand(() => { LoopCurrent = !LoopCurrent; Toast(LoopCurrent ? "Loop: on" : "Loop: off"); });
        ToggleInfoCommand = new RelayCommand(() => ShowInfo = !ShowInfo);
        FrameStepCommand = new RelayCommand(FrameStep);
        ToggleFavoriteCommand = new RelayCommand(ToggleFavorite);
        SubtitleDelayCommand = new RelayCommand(p => { if (p is string s && int.TryParse(s, out var d)) AdjustSubtitleDelay(d); });
        AudioDelayCommand = new RelayCommand(p => { if (p is string s && int.TryParse(s, out var d)) AdjustAudioDelay(d); });
        ResetDelaysCommand = new RelayCommand(() => { SetSubtitleDelay(0); SetAudioDelay(0); });
        ToggleRemainingCommand = new RelayCommand(() => ShowRemaining = !ShowRemaining);
        RetryCommand = new AsyncRelayCommand(() => LoadCurrentAsync(false));
        SkipCommand = new AsyncRelayCommand(NextAsync, () => HasNext);
    }

    private static bool TryParseFloat(object? p, out float f)
    {
        f = 1f;
        if (p is float pf) { f = pf; return true; }
        if (p is double pd) { f = (float)pd; return true; }
        return p is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f);
    }

    // ================================================================== opening media

    /// <summary>Sets the list to play. The view starts playback when it is ready to show video.</summary>
    public void OpenQueue(IReadOnlyList<string> paths, int index)
    {
        _pauseAfterRebuild = false;
        _queue.Set(paths, index);
        _pendingOpen = true;
        _wasPlayingBeforeLeave = false;
        HasError = false;
        UpdateQueueFlags();
        OnPropertyChanged(nameof(HasMedia));
    }

    /// <summary>Starts a new queue right away when the player screen is already showing (e.g. Ctrl+O while watching).</summary>
    private string[] _dropped = [], _forCurrent = [];
    public void OpenQueueAndStart(IReadOnlyList<string> paths, int index, IReadOnlyList<string>? subs = null)
    {
        _dropped = subs?.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
        OpenQueue(paths, index);
        if (_viewAttached && _engine.IsInitialized)
        {
            _pendingOpen = false;
            _ = LoadCurrentAsync(false);
        }
    }

    /// <summary>Called by the view before it attaches the video surface. Rebuilds the engine if needed.</summary>
    public bool PrepareEngine()
    {
        OnPropertyChanged(nameof(SeekStep));
        OnPropertyChanged(nameof(BackHint));
        OnPropertyChanged(nameof(ForwardHint));
        var cfg = EngineConfig.FromSettings(_settings.Current);
        if (!_engine.IsInitialized) _engine.Initialize(cfg);
        else if (_engine.NeedsRecreate(cfg))
        {
            // Subtitle appearance changed in Settings: the native player is rebuilt, so reopen the current video where it was.
            _engine.Recreate(cfg);
            if (!_pendingOpen && HasMedia && CurrentPath != null)
            {
                _pauseAfterRebuild = !_wasPlayingBeforeLeave;
                _forceStartMs = PositionMs;
                _pendingOpen = true;
                _wasPlayingBeforeLeave = false;
            }
        }

        if (!_engine.IsInitialized)
        {
            ShowError(FriendlyErrors.EngineMissing);
            return false;
        }
        _engine.Volume = Volume;
        _engine.Muted = IsMuted;
        return true;
    }

    /// <summary>Called by the view once the video surface is attached.</summary>
    public void OnViewReady()
    {
        if (!_engine.IsInitialized) return;
        _viewAttached = true;
        if (_pendingOpen)
        {
            _pendingOpen = false;
            _ = LoadCurrentAsync(false);
        }
        else if (_wasPlayingBeforeLeave && HasMedia)
        {
            _wasPlayingBeforeLeave = false;
            _engine.Resume();
        }
        _saveTimer.Start();
        if (Timeline.Pending != null) _seekCheck.Start();
        IsFullscreen = _window.IsFullscreen;
        _engine.SetEqualizerPreset(_settings.Current.EqualizerPreset);
        if (!string.IsNullOrEmpty(_settings.Current.AudioDeviceId)) _engine.SetAudioDevice(_settings.Current.AudioDeviceId);
    }

    private async Task LoadCurrentAsync(bool forceFromStart)
    {
        var path = _queue.Current;
        if (path == null) return;

        // Every older pending load becomes stale right now - before anything else can fail or await.
        int token = _loads.Begin();
        var forced = _forceStartMs;
        _forceStartMs = null;

        EndHold();
        SaveProgress(false);            // remember where the previous video stopped
        ResetPerMediaState();

        _prefTimer.Stop();
        _forCurrent = _dropped;
        _dropped = [];
        CoverFrame?.Invoke(null);
        _refreshingText = false;
        _deferredSeek = null;
        _attachedTracks.Clear();
        DurationMs = PositionMs = 0;
        _reloadEpoch++;
        _burst.Reset();
        Timeline.Reset();
        IsScrubbing = false;
        CurrentPath = path;
        Title = Path.GetFileNameWithoutExtension(path);
        IsAudioOnly = MediaFileTypes.IsAudio(path);
        UpdateQueueFlags();
        HasError = false;
        ErrorMessage = "";

        if (!File.Exists(path))
        {
            // The old video must not keep playing behind the error message.
            _engine.Stop();
            _currentItem = null;
            PositionMs = 0;
            DurationMs = 0;
            UpdateTimeTexts();
            ShowError(FriendlyErrors.NotFound);
            return;
        }

        MediaItem? item = null;
        try
        {
            item = await Task.Run(() =>
            {
                var i = _library.UpsertItem(path);
                _library.RecordPlayStart(path);
                return i;
            });
        }
        catch (Exception ex)
        {
            Log.Warn("Library update failed (playback continues)", ex);
        }
        if (!_loads.IsCurrent(token)) return; // another video was requested meanwhile

        _currentItem = item;
        IsFavorite = item?.IsFavorite ?? false;
        var s = _settings.Current;
        long start = forceFromStart || item == null
            ? 0
            : ResumePolicy.ResolveStart(item.PositionMs, item.DurationMs, s.ResumePlayback, s.CompletedThresholdPercent);
        if (forced.HasValue) start = forced.Value;

        DurationMs = item?.DurationMs ?? 0;
        PositionMs = start;
        UpdateTimeTexts();
        Speed = (float)s.DefaultSpeed;

        if (!_engine.Open(path, start, new EngineOpenOptions(s.Decoding, 0, true, IsAudioOnly, s.SubtitleSizePercent)))
        {
            if (!HasError) ShowError(FriendlyErrors.ForOpen(path));
        }
    }

    private void ResetPerMediaState()
    {
        _firstPlayHandled = false;
        _externalSubsLoaded = false;
        _display.ResetAll(_settings.Current.DefaultDisplayMode);
        NotifyDisplayChanged();
        SubtitleTracks.Clear();
        AudioTracks.Clear();
        SubtitleSummary = "Off";
        AudioSummary = "";
        SubtitleDelayMs = _settings.Current.SubtitleDelayMs;
        AudioDelayMs = _settings.Current.AudioDelayMs;
        ActiveFlyout = "";
    }

    public async Task NextAsync()
    {
        if (_queue.MoveNext() == null) return;
        await LoadCurrentAsync(false);
    }

    public async Task PreviousAsync()
    {
        if (PositionMs > 3000 || !_queue.HasPrevious || State == PlaybackState.Ended)
        {
            if (State == PlaybackState.Ended) await LoadCurrentAsync(true);
            else SeekTo(0);
            return;
        }
        _queue.MovePrevious();
        await LoadCurrentAsync(false);
    }

    private void UpdateQueueFlags()
    {
        HasNext = _queue.HasNext;
        HasPrevious = _queue.HasPrevious;
        QueueInfo = _queue.Count > 1 ? $"{_queue.Index + 1} / {_queue.Count}" : "";
    }

    // ================================================================== engine events

    private void OnEngineTime(long ms)
    {
        int revision = Timeline.Revision, session = _engine.Session;
        if (Interlocked.Exchange(ref _timeQueued, 1) != 0) return;
        UiDispatcher.BeginInvoke(() =>
        {
            Interlocked.Exchange(ref _timeQueued, 0);
            if (_disposed || IsScrubbing) return;
            if (Timeline.Pending != null || session != _engine.Session || revision != Timeline.Revision || _engine.CurrentPath != CurrentPath) return;
            // Re-sample on the dispatcher instead of displaying a queued event payload.
            long time = _engine.TimeMs;
            if (!Timeline.Confirm(revision, time, Environment.TickCount64)) return;
            PositionMs = time;
            UpdateTimeTexts();
        }, DispatcherPriority.Background);
    }

    private void ApplyLength(long length)
    {
        if (length <= 0) return;
        DurationMs = length;
        UpdateTimeTexts();
    }

    private void ApplyState(PlaybackState s)
    {
        if (_disposed || (HasError && s == PlaybackState.Stopped)) return;
        State = s;
        IsPlaying = s == PlaybackState.Playing;
        if (s == PlaybackState.Opening) IsBusy = true;
        else if (s == PlaybackState.Playing || s == PlaybackState.Paused || s == PlaybackState.Stopped || s == PlaybackState.Error) IsBusy = false;

        switch (s)
        {
            case PlaybackState.Playing:
                if (!_firstPlayHandled)
                {
                    _firstPlayHandled = true;
                    OnFirstPlaying();
                }
                break;
            case PlaybackState.Paused:
            case PlaybackState.Stopped:
                EndHold();
                SaveProgress(false);
                break;
        }
    }

    private void OnFirstPlaying()
    {
        var s = _settings.Current;
        _engine.SetRate(Speed);
        _engine.SetSubtitleDelayMs(SubtitleDelayMs);
        _engine.SetAudioDelayMs(AudioDelayMs);

        if (!IsAudioOnly && (s.AutoLoadExternalSubtitles || _forCurrent.Length > 0) && CurrentPath != null && !_externalSubsLoaded)
        {
            _externalSubsLoaded = true;
            _ = LoadAutomaticSubtitlesAsync(CurrentPath, s.PreferredSubtitleLanguage != "Off");
        }

        if (!IsAudioOnly) ApplyDisplay();
        RefreshTracks();
        _prefTimer.Stop();
        if (_pauseAfterRebuild) { _pauseAfterRebuild = false; _engine.Pause(); }
        _prefTimer.Start();   // tracks keep appearing for a moment; apply language preferences afterwards
        UpdateInfo();
    }

    private void OnEnded()
    {
        if (_disposed || _engine.CurrentPath != CurrentPath) return;
        PositionMs = DurationMs;
        EndHold();
        var path = CurrentPath;
        long dur = DurationMs;
        if (path != null)
            _progress.Submit(path, () => { try { _library.SaveProgress(path, 0, dur, true); } catch (Exception ex) { Log.Warn("Save progress failed", ex); } });

        if (LoopCurrent)
        {
            RestartCurrent();
            return;
        }
        if (_settings.Current.AutoPlayNext && _queue.HasNext)
        {
            if (Settings.EpisodeNotice) Toast("Playing next episode");
            _ = NextAsync();
            return;
        }
        PositionMs = DurationMs;
        UpdateTimeTexts();
        IsPlaying = false;
    }

    private void RestartCurrent()
    {
        if (CurrentPath == null) return;
        var s = _settings.Current;
        _firstPlayHandled = false;
        _engine.Open(CurrentPath, 0, new EngineOpenOptions(s.Decoding, Rotation, true, IsAudioOnly));
    }

    // ================================================================== transport

    public void TogglePlay()
    {
        if (_refreshingText) { _resumeAfterRefresh = !_resumeAfterRefresh; return; }
        if (HasError || !HasMedia) return;
        switch (State)
        {
            case PlaybackState.Playing:
                _engine.Pause();
                break;
            case PlaybackState.Paused:
                _engine.Resume();
                break;
            case PlaybackState.Ended:
            case PlaybackState.Stopped:
            case PlaybackState.Idle:
                _ = LoadCurrentAsync(State == PlaybackState.Ended);
                break;
        }
    }

    public int SeekStep => Math.Clamp(Settings.SeekSeconds, 1, 60);
    public string BackHint => $"Back {SeekStep} seconds";
    public string ForwardHint => $"Forward {SeekStep} seconds";
    public string SeekFeedback { get; private set; } = "";
    public void SeekRelative(long deltaMs)
    {
        if (!HasMedia || State == PlaybackState.Idle) return;
        if (!CanSeek || IsScrubbing) return;
        long origin = _deferredSeek ?? Timeline.Pending ?? PositionMs;
        long target = Math.Clamp(origin + deltaMs, 0, Math.Max(0, DurationMs - 1));
        SeekTo(target);
        SeekFeedback = _burst.Add(target - origin, Environment.TickCount64);
        OnPropertyChanged(nameof(SeekFeedback));
    }

    public void SeekTo(long ms)
    {
        if (_refreshingText) { _deferredSeek = ms; return; }
        if (State == PlaybackState.Ended || State == PlaybackState.Stopped)
        {
            _forceStartMs = Math.Clamp(ms, 0, Math.Max(0, DurationMs - 1));
            _ = LoadCurrentAsync(true);
            return;
        }
        long max = DurationMs > 0 ? DurationMs : long.MaxValue;
        ms = Math.Clamp(ms, 0, max);
        if (!CanSeek) return;
        ms = Math.Min(ms, DurationMs - 1);
        Timeline.Commit(ms, Environment.TickCount64, IsPlaying ? Speed : 0);
        _seekCheck.Start();
        IsBusy = false;
        _engine.TimeMs = ms;
        PositionMs = ms;
        UpdateTimeTexts();
    }

    /// <summary>Shows the time under the cursor while the seek bar is being dragged.</summary>
    public void PreviewScrub(long ms)
    {
        PositionText = TimeFormat.Format(ms);
        RemainingText = "-" + TimeFormat.Format(Math.Max(0, DurationMs - ms));
    }

    public void StepVolume(int delta)
    {
        if (IsMuted && delta > 0) IsMuted = false;
        Volume += delta;
        Toast("Volume: " + Volume + "%");
    }

    private void FrameStep()
    {
        if (!HasMedia || !RequireVideo()) return;
        if (State == PlaybackState.Playing) _engine.Pause();
        _engine.NextFrame();
    }

    private void UpdateTimeTexts()
    {
        PositionText = TimeFormat.Format(PositionMs);
        DurationText = TimeFormat.Format(DurationMs);
        RemainingText = "-" + TimeFormat.Format(Math.Max(0, DurationMs - PositionMs));
    }

    // ================================================================== speed and press-and-hold

    public void SetSpeed(float speed)
    {
        EndHold();
        speed = PlaybackSpeeds.Clamp(speed);
        Speed = speed;
        int generation = _holdGeneration;
        _engine.SetRate(speed, ok => RunOnUi(() =>
        {
            if (_disposed || generation != _holdGeneration) return;
            if (!ok)
            {
                Speed = PlaybackSpeeds.Clamp(_engine.Rate);
                Toast("Speed change unavailable");
                return;
            }
            Toast("Speed: " + PlaybackSpeeds.Format(speed));
        }));
        UpdateInfo();
    }

    /// <summary>Starts the temporary boost. Returns false when the feature is off or nothing is playing.</summary>
    private int _holdGeneration;
    public bool BeginHold()
    {
        var s = _settings.Current;
        if (!s.HoldToSpeedEnabled || State != PlaybackState.Playing || HasError) return false;
        float target = _hold.Activate(Speed, PlaybackSpeeds.Clamp((float)s.HoldSpeed));
        int generation = ++_holdGeneration;
        var dispatcher = Dispatcher.CurrentDispatcher;
        _engine.SetRate(target, ok => dispatcher.InvokeAsync(() =>
        {
            if (generation != _holdGeneration || !_hold.IsActive) return;
            if (!ok) { EndHold(); Toast("Speed change unavailable"); return; }
            HoldSpeedText = PlaybackSpeeds.Format(target).Replace("x", "×");
            HoldIndicatorVisible = true;
        }));
        return true;
    }

    /// <summary>Always safe to call: restores the previous speed if (and only if) a boost is active.</summary>
    public void EndHold()
    {
        ++_holdGeneration;
        var restore = _hold.Release();
        if (restore.HasValue)
        {
            int generation = _holdGeneration;
            _engine.SetRate(restore.Value, ok => RunOnUi(() =>
            {
                if (ok || _disposed || generation != _holdGeneration) return;
                Speed = PlaybackSpeeds.Clamp(_engine.Rate);
                Toast("Could not restore playback speed");
            }));
        }
        if (HoldIndicatorVisible) HoldIndicatorVisible = false;
    }

    // ================================================================== tracks

    private readonly Dictionary<string,bool> _attachedTracks = new(StringComparer.OrdinalIgnoreCase);
    private int _reloadEpoch;
    public string CaptionSize => Settings.SubtitleSizePercent + "%";
    public event Action<bool>? CaptionSurface;
    public string CaptionMargin => $"{Settings.SubtitleBottomMargin} px";
    public string CaptionOutline => new[] { "Off", "Thin", "Medium", "Thick" }[Math.Clamp(Settings.SubtitleOutlineThickness,0,3)];

    public Task AdjustCaptionStyle(string option)
    {
        if (option == "outline")
            Settings.SubtitleOutlineThickness = (Settings.SubtitleOutlineThickness + 1) % 4;
        else
            Settings.SubtitleBottomMargin = Math.Clamp(Settings.SubtitleBottomMargin + (option == "up" ? 10 : -10), -200, 400);
        OnPropertyChanged(nameof(CaptionMargin));
        OnPropertyChanged(nameof(CaptionOutline));
        return ScheduleCaptionRefresh();
    }

    public Task ResizeCaptions(int delta)
    {
        Settings.SubtitleSizePercent = delta == 0 ? 100 : Math.Clamp(Settings.SubtitleSizePercent + delta, 50, 300);
        OnPropertyChanged(nameof(CaptionSize));
        return ScheduleCaptionRefresh();
    }

    private async Task ScheduleCaptionRefresh()
    {
        _settings.NotifyChanged();
        int media = _reloadEpoch;
        int ticket = ++_resizeRequest;
        await Task.Delay(420);
        if (ticket != _resizeRequest || media != _reloadEpoch) return;
        await _resizeGate.WaitAsync();
        try
        {
            if (ticket == _resizeRequest && media == _reloadEpoch) await ReloadText(media);
        }
        finally { _resizeGate.Release(); }
    }

    private int _resizeRequest;
    private readonly SemaphoreSlim _resizeGate = new(1);
    public event Action<System.Windows.Media.ImageSource?>? CoverFrame;
    private long? _deferredSeek;
    private bool _refreshingText, _resumeAfterRefresh;
    private async Task<System.Windows.Media.Imaging.BitmapSource?> SnapshotAsync(int session)
    {
        var file = Path.Combine(Path.GetTempPath(), $"aven-{Guid.NewGuid():N}.png");
        return await Task.Run(async () =>
        {
            try
            {
                if (!await _engine.CaptureCoverAsync(file, session)) return null;
                for (int i = 0; i < 24 && session == _engine.Session; i++)
                {
                    if (File.Exists(file))
                    {
                        try
                        {
                            using var stream = File.OpenRead(file);
                            var image = new System.Windows.Media.Imaging.BitmapImage();
                            image.BeginInit();
                            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                            image.DecodePixelWidth = 1280;
                            image.StreamSource = stream;
                            image.EndInit();
                            image.Freeze();
                            return image;
                        }
                        catch (IOException) { }
                    }
                    await Task.Delay(20);
                }
            }
            catch (Exception ex) { Log.Warn("Could not retain the current video frame", ex); }
            finally { try { File.Delete(file); } catch (IOException ex) { Log.Warn("Frame cleanup", ex); } }
            return null;
        });
    }

    private async Task ReloadText(int ticket)
    {
        if (_disposed || !CanSeek || IsAudioOnly || CurrentPath == null || !_engine.NeedsRecreate(EngineConfig.FromSettings(Settings))) return;
        EndHold();
        int session = _engine.Session;
        int request = _resizeRequest;
        var still = await SnapshotAsync(session);
        if (_disposed || ticket != _reloadEpoch || request != _resizeRequest || session != _engine.Session) return;
        if (still == null) { Toast("Appearance saved for the next video"); return; }
        CoverFrame?.Invoke(still);
        try
        {
            await UiDispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            if (ticket != _reloadEpoch || request != _resizeRequest || _disposed) return;
            _refreshingText = true;
            _resumeAfterRefresh = State != PlaybackState.Paused;
            await ApplyText(ticket);
        }
        finally
        {
            _refreshingText = false;
            CoverFrame?.Invoke(null);
            var deferred = _deferredSeek;
            _deferredSeek = null;
            if (!_disposed && ticket == _reloadEpoch && deferred.HasValue) SeekTo(deferred.Value);
        }
    }

    private async Task ApplyText(int ticket)
    {
        if (_disposed || CurrentPath == null || IsAudioOnly) return;
        if (!CanSeek) { Toast("Size saved for the next video"); return; }
        EndHold();
        long at = Timeline.Pending ?? _engine.TimeMs;
        var path = CurrentPath;
        bool paused = State == PlaybackState.Paused;
        var (audio, sub) = (_engine.CurrentAudioId, _engine.CurrentSubtitleId);
        var attachments = _attachedTracks.ToArray();
        _prefTimer.Stop();
        Toast("Reloading text subtitles…");
        Timeline.Reset();
        // VLC 3 can inherit the font size from the instance even after a media reload.
        var config = EngineConfig.FromSettings(Settings);
        if (_engine.NeedsRecreate(config))
        {
            try
            {
                if (!await _engine.ReplaceRendererAsync(config, Current, attach => CaptionSurface?.Invoke(attach))) return;
                _engine.SetEqualizerPreset(Settings.EqualizerPreset);
            }
            catch (Exception ex)
            {
                Log.Error("Reattaching video for subtitle sizing failed", ex);
                ShowError("Could not reconnect video. Reopen the file to continue.");
                return;
            }
        }
        if (!_engine.Open(path, at, new EngineOpenOptions(Settings.Decoding, Rotation, true, false, Settings.SubtitleSizePercent)))
        { Toast("Could not reload subtitles"); return; }
        bool Current() => !_disposed && ticket == _reloadEpoch && path == CurrentPath;
        for (int n = 0; n < 120 && Current() && _engine.State != PlaybackState.Playing; n++) await Task.Delay(50);
        if (!Current()) return;
        if (_engine.State != PlaybackState.Playing) { Toast("Subtitle reload could not be confirmed"); return; }
        if (paused) _engine.Pause();
        if (!string.IsNullOrEmpty(Settings.AudioDeviceId)) _engine.SetAudioDevice(Settings.AudioDeviceId);
        _engine.Volume = Volume;
        _engine.Muted = IsMuted;
        _engine.SetRate(Speed);
        _engine.TimeMs = at;
        ApplyDisplay();
        foreach (var item in attachments)
        {
            if (!Current()) return;
            if (item.Value) await _engine.AddSubtitleFileAsync(item.Key, false);
            else await _engine.AddAudioFileAsync(item.Key, false);
        }
        for (int i=0; i<45 && Current(); i++)
        {
            if ((audio < 0 || _engine.GetAudioTracks().Any(t=>t.Id==audio)) &&
                (sub < 0 || _engine.GetSubtitleTracks().Any(t=>t.Id==sub))) break;
            await Task.Delay(25);
        }
        if (!Current()) return;
        _engine.SetAudioTrack(audio);
        _engine.SetSubtitle(sub);
        _engine.SetAudioDelayMs(AudioDelayMs);
        _engine.SetSubtitleDelayMs(SubtitleDelayMs);
        // Re-evaluate cues that began before the reload after selecting the track.
        for (int i=0; i<40 && Current(); i++)
        {
            await Task.Delay(25);
            if (_engine.CurrentSubtitleId == sub && _engine.CurrentAudioId == audio) break;
        }
        if (!Current()) return;
        _engine.TimeMs = paused ? at : Math.Max(at, _engine.TimeMs);
        for (int i=0; i<30 && Current(); i++)
        {
            await Task.Delay(20);
            if ((_engine.MediaPlayer?.IsPlaying == true || paused) && Math.Abs(_engine.TimeMs - at) < 1800) break;
        }
        if (!Current()) return;
        var rendered = await SnapshotAsync(_engine.Session);
        for (int attempt = 0; rendered == null && Current() && attempt < 3; attempt++)
        {
            await Task.Delay(45);
            if (!Current()) return;
            rendered = await SnapshotAsync(_engine.Session);
        }
        if (!Current()) return;
        if (rendered == null) Toast("Could not verify the refreshed frame");
        else if (ToastText == "Reloading text subtitles…") ToastVisible = false;
        if (_resumeAfterRefresh && paused) _engine.Resume();
        if (!_resumeAfterRefresh && !paused) _engine.Pause();
        RefreshTracks();
        if (_engine.CurrentSubtitleId != sub || _engine.CurrentAudioId != audio) Toast("Check track selection after reload");
    }

    private void RefreshTracks()
    {
        if (!_engine.IsInitialized) return;
        int curSub = _engine.CurrentSubtitleId;
        int curAudio = _engine.CurrentAudioId;
        ReplaceTracks(SubtitleTracks, _engine.GetSubtitleTracks(), curSub);
        ReplaceTracks(AudioTracks, _engine.GetAudioTracks(), curAudio);
        UpdateSummaries();
    }

    private static void ReplaceTracks(ObservableCollection<TrackInfo> target, List<TrackInfo> fresh, int selectedId)
    {
        target.Clear();
        foreach (var t in fresh)
        {
            t.IsSelected = t.Id == selectedId;
            target.Add(t);
        }
    }

    private void UpdateSummaries()
    {
        SubtitleSummary = SubtitleTracks.FirstOrDefault(t => t.IsSelected && !t.IsOff)?.Name ?? "Off";
        AudioSummary = AudioTracks.FirstOrDefault(t => t.IsSelected && !t.IsOff)?.Name ?? "";
        UpdateInfo();
    }

    private void ApplyTrackPreferences()
    {
        var s = _settings.Current;

        string pref = s.PreferredSubtitleLanguage;
        if (_forCurrent.Length > 0) pref = "";
        if (pref == "Off")
        {
            SelectSubtitle(-1, false);
        }
        else if (!string.IsNullOrWhiteSpace(pref))
        {
            var match = SubtitleTracks.FirstOrDefault(t => !t.IsOff && t.Name.Contains(pref, StringComparison.OrdinalIgnoreCase));
            if (match != null) SelectSubtitle(match.Id, false);
        }

        string apref = s.PreferredAudioLanguage;
        if (!string.IsNullOrWhiteSpace(apref))
        {
            var match = AudioTracks.FirstOrDefault(t => !t.IsOff && t.Name.Contains(apref, StringComparison.OrdinalIgnoreCase));
            if (match != null && !match.IsSelected) SelectAudio(match.Id, false);
        }
    }

    public void SelectSubtitle(int id, bool announce)
    {
        _engine.SetSubtitle(id);
        _ = CheckTrack(true, id, announce);
    }

    public void SelectAudio(int id, bool announce)
    {
        _engine.SetAudioTrack(id);
        _ = CheckTrack(false, id, announce);
    }

    private async Task CheckTrack(bool subtitle, int id, bool announce)
    {
        var path = CurrentPath;
        await Task.Delay(260);
        if (_disposed || path != CurrentPath) return;
        RefreshTracks();
        if (!announce) return;
        if ((subtitle ? _engine.CurrentSubtitleId : _engine.CurrentAudioId) != id) Toast("Track change not confirmed");
        else Toast(subtitle ? SubtitleSummary : AudioTracks.FirstOrDefault(t => t.Id == id)?.Name ?? "Audio");
    }

    private void CycleSubtitle(int direction)
    {
        var ids = SubtitleTracks.Where(t => !t.IsOff).Select(t => t.Id).ToList();
        int current = SubtitleTracks.FirstOrDefault(t => t.IsSelected)?.Id ?? -1;
        int next = direction > 0 ? TrackCycler.Next(ids, current) : TrackCycler.Previous(ids, current);
        SelectSubtitle(next, true);
    }

    private void CycleAudio(int direction)
    {
        var ids = AudioTracks.Where(t => !t.IsOff).Select(t => t.Id).ToList();
        if (ids.Count == 0) { Toast("No other audio tracks"); return; }
        int current = AudioTracks.FirstOrDefault(t => t.IsSelected)?.Id ?? -1;
        int idx = ids.IndexOf(current);
        int next = direction > 0 ? ids[(idx + 1) % ids.Count] : ids[(idx - 1 + ids.Count) % ids.Count];
        SelectAudio(next, true);
    }

    /// <summary>Loads a subtitle file the user chose. The success message is shown only if LibVLC really accepted it.</summary>
    public void LoadSubtitleFile(string path) => _ = LoadSubtitleFileAsync(path);

    public async Task LoadSubtitleFileAsync(string path)
    {
        if (!_engine.IsInitialized || !HasMedia) return;
        if (IsAudioOnly) { Toast("Subtitles aren't available for audio files"); return; }
        bool exists = File.Exists(path);
        int epoch = _reloadEpoch;
        bool added = false;
        if (ExternalTrackFeedback.CanAttemptSubtitle(path, exists))
        {
            try { added = await _engine.AddSubtitleFileAsync(path, true); }
            catch (Exception ex) { Log.Warn("Loading subtitle failed: " + path, ex); }
        }
        if (epoch != _reloadEpoch) return;
        if (added) _attachedTracks[path] = true;
        Toast(ExternalTrackFeedback.Subtitle(path, exists, added));
        if (added) { _trackTimer.Stop(); _trackTimer.Start(); }
    }

    /// <summary>Same-name subtitle files found next to the video. Failures are logged; the user is told only if none could be used.</summary>
    private async Task LoadAutomaticSubtitlesAsync(string videoPath, bool selectFirst)
    {
        int epoch = _reloadEpoch;
        var explicitSubs = _forCurrent;
        var found = Settings.AutoLoadExternalSubtitles ? await Task.Run(() => SubtitleFinder.Find(videoPath)) : [];
        var subs = explicitSubs.Concat(found).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (explicitSubs.Length > 0) selectFirst = true;
        if (subs.Count == 0) return;
        int loaded = 0;
        for (int i = 0; i < subs.Count; i++)
        {
            if (epoch != _reloadEpoch || !string.Equals(videoPath, CurrentPath, StringComparison.OrdinalIgnoreCase)) return;   // video changed meanwhile
            try
            {
                if (await _engine.AddSubtitleFileAsync(subs[i], i == 0 && selectFirst)) { if (epoch != _reloadEpoch) return; loaded++; _attachedTracks[subs[i]] = true; }
                else Log.Warn("LibVLC did not accept subtitle file " + subs[i]);
            }
            catch (Exception ex) { Log.Warn("Could not load subtitle " + subs[i], ex); }
        }
        if (loaded == 0 && string.Equals(videoPath, CurrentPath, StringComparison.OrdinalIgnoreCase))
            Toast("Found subtitle files next to the video, but none could be loaded");
        else if (loaded > 0) { _trackTimer.Stop(); _trackTimer.Start(); }
    }

    private void LoadSubtitleFromDialog()
    {
        if (!RequireVideo()) return;
        var path = _dialogs.PickSubtitle();
        if (path != null) LoadSubtitleFile(path);
    }

    private void LoadAudioFromDialog()
    {
        var path = _dialogs.PickAudio();
        if (path != null) _ = LoadExternalAudioAsync(path);
    }

    /// <summary>Attaches an extra audio track to the playing VIDEO (standalone audio playback is a separate feature).</summary>
    private async Task LoadExternalAudioAsync(string path)
    {
        if (!HasMedia || !_engine.IsInitialized) return;
        if (IsAudioOnly) { Toast("Open a video first to add an extra audio track"); return; }
        bool exists = File.Exists(path);
        int epoch = _reloadEpoch;
        bool added = false;
        if (ExternalTrackFeedback.CanAttemptAudio(path, exists))
        {
            try { added = await _engine.AddAudioFileAsync(path, true); }
            catch (Exception ex) { Log.Warn("Loading audio failed: " + path, ex); }
        }
        if (epoch != _reloadEpoch) return;
        if (added) _attachedTracks[path] = false;
        Toast(ExternalTrackFeedback.Audio(path, exists, added));
        if (added) { _trackTimer.Stop(); _trackTimer.Start(); }
    }

    private void AdjustSubtitleDelay(int deltaMs) => SetSubtitleDelay(SubtitleDelayMs + deltaMs);
    private void AdjustAudioDelay(int deltaMs) => SetAudioDelay(AudioDelayMs + deltaMs);

    private void SetSubtitleDelay(int ms)
    {
        ms = Math.Clamp(ms, -60000, 60000);
        SubtitleDelayMs = ms;
        _engine.SetSubtitleDelayMs(ms);
        Toast("Subtitle delay: " + TimeFormat.FormatDelay(ms));
    }

    private void SetAudioDelay(int ms)
    {
        ms = Math.Clamp(ms, -60000, 60000);
        AudioDelayMs = ms;
        _engine.SetAudioDelayMs(ms);
        Toast("Audio delay: " + TimeFormat.FormatDelay(ms));
    }

    // ================================================================== display

    public void SetViewSize(int pixelWidth, int pixelHeight)
    {
        _viewW = pixelWidth;
        _viewH = pixelHeight;
        _displayTimer.Stop();
        _displayTimer.Start();
    }

    /// <summary>Picture-only features do nothing for audio files; tell the user instead of failing silently.</summary>
    private bool RequireVideo()
    {
        if (!IsAudioOnly) return true;
        Toast("That only applies to videos");
        return false;
    }

    private void SetDisplayMode(DisplayMode mode)
    {
        if (!RequireVideo()) return;
        _display.SetMode(mode);
        NotifyDisplayChanged();
        ApplyDisplay();
        Toast("Display: " + DisplayModeText);
    }

    private void ChangeZoom(double factor)
    {
        if (!RequireVideo()) return;
        if (!_display.ZoomBy(factor)) { Toast("Zoom isn't available while stretched"); return; }
        NotifyDisplayChanged();
        ApplyDisplay();
        Toast("Zoom: " + ZoomText);
    }

    private void Rotate()
    {
        if (!HasMedia || !RequireVideo()) return;
        int next = _display.Rotate();
        NotifyDisplayChanged();
        long pos = PositionMs;
        _firstPlayHandled = false;   // re-apply speed, tracks and display after the reload
        _externalSubsLoaded = false; // external subtitle files are attached again to the reloaded media
        _engine.Reopen(pos, next);
        Toast("Rotation: " + RotationText);
    }

    private void ApplyDisplay()
    {
        if (!_engine.IsInitialized || IsAudioOnly) return;
        var (vw, vh) = _engine.GetVideoSize();
        _engine.ApplyDisplay(_display.ToPlan(vw, vh, _viewW, _viewH));
        UpdateInfo();
    }

    // ================================================================== misc actions

    private void TakeScreenshot()
    {
        if (!HasMedia || !RequireVideo()) return;
        try
        {
            Directory.CreateDirectory(AppPaths.ScreenshotDir);
            var name = Title.Length > 40 ? Title.Substring(0, 40) : Title;
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            var file = Path.Combine(AppPaths.ScreenshotDir, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            Toast(_engine.Snapshot(file) ? "Screenshot saved to Pictures" : "Couldn't take a screenshot");
        }
        catch (Exception ex)
        {
            Log.Warn("Screenshot failed", ex);
            Toast("Couldn't take a screenshot");
        }
    }

    private void ToggleFavorite()
    {
        var path = CurrentPath;
        if (path == null) return;
        IsFavorite = !IsFavorite;
        bool fav = IsFavorite;
        _ = Task.Run(() => { try { _library.SetFavorite(path, fav); } catch (Exception ex) { Log.Warn("Favorite failed", ex); } });
        Toast(fav ? "Added to favourites" : "Removed from favourites");
    }

    private void UpdateInfo()
    {
        if (!ShowInfo) { InfoText = ""; return; }
        var (w, h) = _engine.GetVideoSize();
        var parts = new List<string>();
        if (w > 0 && h > 0) parts.Add($"{w}\u00D7{h}");
        parts.Add(SpeedText);
        if (!string.IsNullOrEmpty(AudioSummary)) parts.Add("Audio: " + AudioSummary);
        parts.Add("Subtitles: " + SubtitleSummary);
        parts.Add("Decoding: " + _settings.Current.Decoding);
        InfoText = string.Join("   \u2022   ", parts);
    }

    private void ToggleFlyout(string name)
    {
        ActiveFlyout = ActiveFlyout == name ? "" : name;
        if (ActiveFlyout == "Subtitles" || ActiveFlyout == "Audio") RefreshTracks();
    }

    public void CloseFlyout() => ActiveFlyout = "";

    public void Toast(string text)
    {
        ToastText = text;
        ToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void ShowError(string message)
    {
        EndHold();
        ErrorMessage = message;
        HasError = true;
        IsBusy = false;
        IsPlaying = false;
        State = PlaybackState.Error;
        ActiveFlyout = "";
    }

    // ================================================================== screen changes and shutdown

    private void OnScreenChanged(Screen screen)
    {
        if (screen == Screen.Player || !_viewAttached) return;
        _reloadEpoch++;
        _viewAttached = false;
        // Leaving the player (Home or Settings): stop any boost, remember where we are, pause.
        EndHold();
        _wasPlayingBeforeLeave = State == PlaybackState.Playing;
        if (_wasPlayingBeforeLeave) _engine.Pause();
        SaveProgress(false);
        _saveTimer.Stop();
        _seekCheck.Stop();
        ActiveFlyout = "";
        if (_window.IsFullscreen) _window.SetFullscreen(false);
    }

    private void GoBackToHome()
    {
        _loads.Invalidate();   // a load still in flight must not start playing after we left
        EndHold();
        SaveProgress(false);
        _engine.Stop();
        _wasPlayingBeforeLeave = false;
        _nav.GoTo(Screen.Home);
    }

    /// <summary>Mouse/keyboard handlers call this when the window loses focus or the view unloads.</summary>
    public void OnFocusLost() => EndHold();

    private readonly OrderedProgress _progress = new();
    private void SaveProgress(bool synchronous)
    {
        var path = CurrentPath;
        if (path == null || DurationMs <= 0 || HasError || _engine.CurrentPath != path) return;
        long pos = PositionMs, dur = DurationMs;
        bool completed = ResumePolicy.IsCompleted(pos, dur, _settings.Current.CompletedThresholdPercent);
        void Write()
        {
            try { _library.SaveProgress(path, pos, dur, completed); }
            catch (Exception ex) { Log.Warn("Saving progress failed", ex); }
        }
        _progress.Submit(path, Write, synchronous);
    }

    public void Shutdown()
    {
        if (_disposed) return;
        EndHold();
        SaveProgress(true);
        _progress.Flush();
        _reloadEpoch++;
        _saveTimer.Stop();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Shutdown();
        _disposed = true;
        _seekCheck.Stop();
        _trackTimer.Stop();
        _prefTimer.Stop();
        _toastTimer.Stop();
        _nav.Changed -= OnScreenChanged;
        _engine.TimeChanged -= OnEngineTime;
        _engine.Dispose();
    }

    // ================================================================== shortcuts

    public bool Execute(ShortcutAction action)
    {
        if (!HasMedia && action != ShortcutAction.ExitFullscreen) return false;
        switch (action)
        {
            case ShortcutAction.PlayPause: TogglePlay(); return true;
            case ShortcutAction.SeekBackSmall: SeekRelative(-1000L * Math.Clamp(Settings.SeekSeconds,1,60)); return true;
            case ShortcutAction.SeekForwardSmall: SeekRelative(1000L * Math.Clamp(Settings.SeekSeconds,1,60)); return true;
            case ShortcutAction.SeekBackLarge: SeekRelative(-30000); return true;
            case ShortcutAction.SeekForwardLarge: SeekRelative(30000); return true;
            case ShortcutAction.VolumeUp: StepVolume(5); return true;
            case ShortcutAction.VolumeDown: StepVolume(-5); return true;
            case ShortcutAction.Mute: IsMuted = !IsMuted; Toast(IsMuted ? "Muted" : "Volume: " + Volume + "%"); return true;
            case ShortcutAction.Fullscreen: _window.ToggleFullscreen(); return true;
            case ShortcutAction.ExitFullscreen:
                if (_window.IsFullscreen) { _window.SetFullscreen(false); return true; }
                return false;
            case ShortcutAction.NextSubtitle: if (RequireVideo()) CycleSubtitle(1); return true;
            case ShortcutAction.PreviousSubtitle: if (RequireVideo()) CycleSubtitle(-1); return true;
            case ShortcutAction.LoadSubtitle: LoadSubtitleFromDialog(); return true;
            case ShortcutAction.NextAudio: CycleAudio(1); return true;
            case ShortcutAction.PreviousAudio: CycleAudio(-1); return true;
            case ShortcutAction.SpeedDown: SetSpeed(PlaybackSpeeds.Previous(Speed)); return true;
            case ShortcutAction.SpeedUp: SetSpeed(PlaybackSpeeds.Next(Speed)); return true;
            case ShortcutAction.SpeedReset: SetSpeed(1f); return true;
            case ShortcutAction.NextVideo:
                if (HasNext) _ = NextAsync(); else Toast("This is the last video");
                return true;
            case ShortcutAction.PreviousVideo: _ = PreviousAsync(); return true;
            case ShortcutAction.FrameStep: FrameStep(); return true;
            case ShortcutAction.Screenshot: TakeScreenshot(); return true;
            case ShortcutAction.ToggleLoop: ToggleLoopCommand.Execute(null); return true;
            case ShortcutAction.ToggleInfo: ShowInfo = !ShowInfo; return true;
            case ShortcutAction.CycleDisplayMode: SetDisplayMode(DisplayMath.NextMode(DisplayMode)); return true;
            case ShortcutAction.ZoomIn: ChangeZoom(1.1); return true;
            case ShortcutAction.ZoomOut: ChangeZoom(1 / 1.1); return true;
            case ShortcutAction.ZoomReset:
                if (RequireVideo()) { _display.ResetZoom(); NotifyDisplayChanged(); ApplyDisplay(); Toast("Zoom: 100%"); }
                return true;
            case ShortcutAction.SubtitleDelayMinus: if (RequireVideo()) AdjustSubtitleDelay(-50); return true;
            case ShortcutAction.SubtitleDelayPlus: if (RequireVideo()) AdjustSubtitleDelay(50); return true;
            case ShortcutAction.AudioDelayMinus: AdjustAudioDelay(-50); return true;
            case ShortcutAction.AudioDelayPlus: AdjustAudioDelay(50); return true;
        }
        return false;
    }
}
