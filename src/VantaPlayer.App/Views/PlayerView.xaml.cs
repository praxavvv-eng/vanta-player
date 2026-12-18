using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Desktop.Controls;
using VantaPlayer.Desktop.Services;
using VantaPlayer.Desktop.ViewModels;

namespace VantaPlayer.Desktop.Views;

/// <summary>
/// Player screen plumbing: attaches the LibVLC surface, auto-hides controls, and turns raw mouse/keyboard
/// input into view-model calls (click, double-click, press-and-hold speed boost, seek-bar scrubbing).
/// </summary>
public partial class PlayerView : UserControl
{
    private PlayerViewModel? _vm;
    private readonly SettingsService _settings;
    private readonly ShortcutRouter _router;
    private readonly WindowService _window;
    private readonly MediaOpener _opener;

    private readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _holdTimer = new();
    private readonly DispatcherTimer _holdWatchdog = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _clickTimer = new() { Interval = TimeSpan.FromMilliseconds(260) };

    private DateTime _lastActivity = DateTime.UtcNow;
    private Point _lastMouse;
    private bool _controlsVisible = true;
    private bool _pressing, _holdFired, _ignoreUp;
    private bool _scrubbing;
    private bool _attached;

    public PlayerView()
    {
        var sp = ((App)Application.Current).Services;
        _settings = sp.GetRequiredService<SettingsService>();
        _router = sp.GetRequiredService<ShortcutRouter>();
        _window = sp.GetRequiredService<WindowService>();
        _opener = sp.GetRequiredService<MediaOpener>();

        InitializeComponent();

        DataContextChanged += (_, _) => BindViewModel(DataContext as PlayerViewModel);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += (_, _) => ReportViewSize();

        _hideTimer.Tick += OnHideTick;
        _holdTimer.Tick += OnHoldTick;
        _holdWatchdog.Tick += OnHoldWatchdog;
        _clickTimer.Tick += (_, _) => { _clickTimer.Stop(); _vm?.TogglePlay(); };

        // Mouse surface
        Surface.MouseLeftButtonDown += Surface_MouseLeftButtonDown;
        Surface.MouseLeftButtonUp += (_, _) => EndPress(true);
        Surface.LostMouseCapture += (_, _) => { if (_pressing) EndPress(false); };

        // Activity, wheel, keys, drag and drop on the overlay
        Overlay.PreviewMouseMove += Overlay_PreviewMouseMove;
        Overlay.PreviewMouseDown += (_, _) => Ping();
        Overlay.MouseWheel += Overlay_MouseWheel;
        Overlay.PreviewKeyDown += Overlay_PreviewKeyDown;
        Overlay.DragOver += (_, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
        Overlay.Drop += Overlay_Drop;

        // Seek bar
        SeekSlider.PreviewMouseLeftButtonDown += (_, _) => { _scrubbing = true; if (_vm != null) _vm.IsScrubbing = true; };
        SeekSlider.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => FinishScrub()), true);
        SeekSlider.LostMouseCapture += (_, _) => FinishScrub();
        SeekSlider.ValueChanged += (_, e) =>
        {
            if (_scrubbing && _vm != null) _vm.PreviewScrub((long)e.NewValue);
        };

        // Top bar: drag the window, double-click to maximise
        TopBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) _window.ToggleMaximize();
            else _window.DragWindow();
        };
        MinButton.Click += (_, _) => _window.Minimize();
        MaxButton.Click += (_, _) => _window.ToggleMaximize();
        CloseButton.Click += (_, _) => _window.CloseWindow();
    }

    // ================================================================ lifetime

    private void BindViewModel(PlayerViewModel? vm)
    {
        if (_vm != null) _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = vm;
        // Content hosted inside the VideoView overlay doesn't inherit our DataContext, so set it explicitly.
        Overlay.DataContext = vm;
        if (vm != null) vm.PropertyChanged += OnVmPropertyChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        _attached = true;

        bool engineOk = _vm.PrepareEngine();
        if (engineOk)
        {
            try { Video.MediaPlayer = _vm.Engine.MediaPlayer; }
            catch (Exception ex) { Log.Error("Attaching the video surface failed", ex); }
        }

        if (Application.Current.MainWindow is Window w)
        {
            w.Deactivated += OnWindowDeactivated;
            w.StateChanged += OnWindowStateChanged;
        }
        UpdateMaxIcon();
        ReportViewSize();
        SyncSlider();
        UpdateFlyouts(false);

        _hideTimer.Start();
        ShowControls();
        Overlay.Focus();

        // Give the native surface a moment to get its window handle before starting playback.
        Dispatcher.BeginInvoke(() => { if (_attached) _vm?.OnViewReady(); }, DispatcherPriority.Background);
        Motion.EnterScreen(this);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _attached = false;
        _hideTimer.Stop();
        _holdTimer.Stop();
        _holdWatchdog.Stop();
        _clickTimer.Stop();
        _vm?.OnFocusLost();
        if (Application.Current.MainWindow is Window w)
        {
            w.Deactivated -= OnWindowDeactivated;
            w.StateChanged -= OnWindowStateChanged;
        }
        try { Video.MediaPlayer = null; }
        catch (Exception ex) { Log.Warn("Detaching the video surface failed", ex); }
        try { Video.Dispose(); }
        catch (Exception ex) { Log.Warn("Disposing the video surface failed", ex); }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        // Losing focus must never leave the player boosted. Wait a moment so that a hand-over between the main
        // window and the video overlay window (which is not a real focus loss) is not mistaken for one.
        Dispatcher.BeginInvoke(() =>
        {
            if (WindowService.IsAppActive()) return;
            EndPress(false);
            _vm?.OnFocusLost();
        }, DispatcherPriority.Background);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateMaxIcon();

    private void UpdateMaxIcon()
    {
        bool maximized = Application.Current.MainWindow?.WindowState == WindowState.Maximized;
        MaxIcon.Data = (Geometry?)Application.Current.TryFindResource(maximized ? "Icon.Restore" : "Icon.Maximize");
    }

    private void ReportViewSize()
    {
        if (_vm == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        _vm.SetViewSize((int)Math.Round(ActualWidth * dpi.DpiScaleX), (int)Math.Round(ActualHeight * dpi.DpiScaleY));
    }

    // ================================================================ view-model changes

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PlayerViewModel.PositionMs):
            case nameof(PlayerViewModel.DurationMs):
                SyncSlider();
                break;
            case nameof(PlayerViewModel.ActiveFlyout):
                if (_pressing) EndPress(false);
                UpdateFlyouts(true);
                Ping();
                break;
            case nameof(PlayerViewModel.ToastVisible):
                if (_vm!.ToastVisible) Motion.Show(ToastPill, 160, 6); else Motion.Hide(ToastPill, 220);
                break;
            case nameof(PlayerViewModel.HoldIndicatorVisible):
                if (_vm!.HoldIndicatorVisible) Motion.Show(HoldPill, 140, 6); else Motion.Hide(HoldPill, 140);
                break;
            case nameof(PlayerViewModel.IsPlaying):
                FlashPlayState();
                if (!_vm!.IsPlaying) ShowControls();
                break;
            case nameof(PlayerViewModel.HasError):
                if (_vm!.HasError) ShowControls();
                break;
            case nameof(PlayerViewModel.IsAudioOnly):
                if (_vm!.IsAudioOnly) ShowControls();   // nothing to look at: keep the controls on screen
                break;
        }
    }

    private void SyncSlider()
    {
        if (_vm == null) return;
        double max = Math.Max(1, _vm.DurationMs);
        if (Math.Abs(SeekSlider.Maximum - max) > 0.5) SeekSlider.Maximum = max;
        if (!_scrubbing) SeekSlider.Value = Math.Min(max, _vm.PositionMs);
    }

    private void FinishScrub()
    {
        if (!_scrubbing) return;
        _scrubbing = false;
        if (_vm == null) return;
        _vm.IsScrubbing = false;
        _vm.SeekTo((long)SeekSlider.Value);
    }

    private void UpdateFlyouts(bool animate)
    {
        string active = _vm?.ActiveFlyout ?? "";
        SetFlyout(SubtitlesFlyout, active == "Subtitles", animate);
        SetFlyout(AudioFlyout, active == "Audio", animate);
        SetFlyout(SpeedFlyout, active == "Speed", animate);
        SetFlyout(DisplayFlyout, active == "Display", animate);
        SetFlyout(MoreFlyout, active == "More", animate);
    }

    private static void SetFlyout(FrameworkElement flyout, bool open, bool animate)
    {
        if (open)
        {
            if (flyout.Visibility != Visibility.Visible) Motion.Show(flyout, 170, 10);
        }
        else if (flyout.Visibility == Visibility.Visible)
        {
            if (animate) Motion.Hide(flyout, 120); else flyout.Visibility = Visibility.Collapsed;
        }
    }

    private void FlashPlayState()
    {
        if (_vm == null || _vm.State == VantaPlayer.Core.Models.PlaybackState.Opening || _vm.State == VantaPlayer.Core.Models.PlaybackState.Idle) return;
        // Brief centre badge showing the new state (like a TV remote). Skipped while loading.
        var key = _vm.IsPlaying ? "Play" : "Pause";
        FlashIcon.Data = (Geometry?)Application.Current.TryFindResource("Icon." + key);
        Motion.Show(FlashBadge, 120, 0);
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(520) };
        t.Tick += (_, _) => { t.Stop(); Motion.Hide(FlashBadge, 260); };
        t.Start();
    }

    // ================================================================ auto-hide controls

    private void Ping() => _lastActivity = DateTime.UtcNow;

    private void ShowControls()
    {
        Ping();
        if (!_controlsVisible)
        {
            _controlsVisible = true;
            ControlsLayer.IsHitTestVisible = true;
            Motion.FadeTo(ControlsLayer, 1, 160);
        }
        Overlay.Cursor = null;
    }

    private void HideControls()
    {
        if (!_controlsVisible) return;
        _controlsVisible = false;
        ControlsLayer.IsHitTestVisible = false;
        Motion.FadeTo(ControlsLayer, 0, 260);
        Overlay.Cursor = Cursors.None;
    }

    private void OnHideTick(object? sender, EventArgs e)
    {
        if (_vm == null || !_controlsVisible) return;
        bool keepVisible = !_vm.IsPlaying || _vm.IsAudioOnly || _vm.HasError || !string.IsNullOrEmpty(_vm.ActiveFlyout)
                           || _scrubbing || BottomPanel.IsMouseOver || TopBar.IsMouseOver;
        if (keepVisible) { Ping(); return; }
        if ((DateTime.UtcNow - _lastActivity).TotalSeconds >= _settings.Current.AutoHideSeconds) HideControls();
    }

    private void Overlay_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(Overlay);
        // Ignore tiny jitter and synthetic moves caused by layout changes.
        if (Math.Abs(p.X - _lastMouse.X) < 2 && Math.Abs(p.Y - _lastMouse.Y) < 2) return;
        _lastMouse = p;
        ShowControls();
    }

    // ================================================================ mouse: click, double-click, press-and-hold

    private void Surface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm == null) return;
        ShowControls();
        Overlay.Focus();

        if (!string.IsNullOrEmpty(_vm.ActiveFlyout))
        {
            // Clicking the picture closes an open menu and nothing else.
            _vm.CloseFlyout();
            _ignoreUp = true;
            return;
        }
        if (e.ClickCount >= 2)
        {
            _clickTimer.Stop();
            _ignoreUp = true;
            _window.ToggleFullscreen();
            return;
        }

        _pressing = true;
        _holdFired = false;
        _ignoreUp = false;
        Surface.CaptureMouse();
        _holdTimer.Stop();
        _holdTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settings.Current.HoldThresholdMs, 120, 800));
        _holdTimer.Start();
    }

    private void OnHoldTick(object? sender, EventArgs e)
    {
        _holdTimer.Stop();
        if (!_pressing || _vm == null) return;
        if (_vm.BeginHold())
        {
            _holdFired = true;
            _holdWatchdog.Start();
        }
    }

    /// <summary>Safety net: if a release was somehow missed, the boost still ends within ~150 ms.</summary>
    private void OnHoldWatchdog(object? sender, EventArgs e)
    {
        if (!_holdFired) { _holdWatchdog.Stop(); return; }
        if (Mouse.LeftButton != MouseButtonState.Pressed || !_pressing) EndPress(false);
    }

    private void EndPress(bool fromMouseUp)
    {
        _holdTimer.Stop();
        _holdWatchdog.Stop();
        bool wasPressing = _pressing;
        _pressing = false;
        if (Surface.IsMouseCaptured) Surface.ReleaseMouseCapture();

        if (_holdFired)
        {
            _holdFired = false;
            _vm?.EndHold();          // restore the previous speed immediately
            return;
        }
        _vm?.EndHold();              // harmless when nothing is active; guarantees "never stuck"

        if (fromMouseUp && wasPressing && !_ignoreUp)
        {
            // A short press is a click: wait briefly in case it becomes a double-click.
            _clickTimer.Stop();
            _clickTimer.Start();
        }
    }

    private void Overlay_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_vm == null) return;
        _vm.StepVolume(e.Delta > 0 ? 5 : -5);
        ShowControls();
        e.Handled = true;
    }

    // ================================================================ keyboard and drop

    private void Overlay_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        ShowControls();
        if (_router.HandleKey(e, false)) e.Handled = true;
    }

    private async void Overlay_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            try { await _opener.OpenPathsAsync(files); }
            catch (Exception ex) { Log.Warn("Drop failed", ex); }
        }
    }
}
