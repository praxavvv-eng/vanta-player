using VantaPlayer.Core.Services;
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
    private readonly DispatcherTimer _clickTimer = new() { Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime()) };

    private DateTime _lastActivity = DateTime.UtcNow;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();
    private Point _lastMouse;
    private Point _pressOrigin;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out System.Drawing.Point position);
    private Point ScreenPointer() => GetCursorPos(out var p) ? new Point(p.X,p.Y) : _lastMouse;
    private bool _controlsVisible => ControlsLayer.IsHitTestVisible;
    private bool _pressing, _holdFired, _ignoreUp;
    private bool _scrubbing, _tabNavigation;
    private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(460) };
    private readonly DispatcherTimer _jumpTimer = new() { Interval = TimeSpan.FromMilliseconds(750) };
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

        _flashTimer.Tick += (_, _) => { _flashTimer.Stop(); Motion.Hide(FlashBadge); };
        _jumpTimer.Tick += (_, _) => { _jumpTimer.Stop(); Motion.Hide(Jump); };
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
        Overlay.PreviewMouseDown += (_, _) => { _tabNavigation = false; Ping(); };
        Overlay.MouseWheel += Overlay_MouseWheel;
        Overlay.PreviewKeyDown += Overlay_PreviewKeyDown;
        Overlay.DragOver += (_, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
        Overlay.Drop += Overlay_Drop;

        // Own the entire pointer sequence. The WPF Thumb never captures or pages.
        SeekSlider.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, e) =>
        {
            e.Handled = true;
            if (_vm == null || !_vm.Timeline.Begin(_vm.DurationMs, _vm.CanSeek)) return;
            _clickTimer.Stop();
            EndPress(false);
            _scrubbing = _vm.IsScrubbing = true;
            if (!SeekSlider.CaptureMouse()) { CancelScrub(); return; }
            ShowControls();
            PreviewAt(Timeline.RailX(e.GetPosition(SeekSlider).X, SeekSlider.ActualWidth));
        }), true);
        SeekSlider.PreviewMouseMove += (_, e) =>
        {
            double x = Timeline.RailX(e.GetPosition(SeekSlider).X, SeekSlider.ActualWidth);
            if (_scrubbing) PreviewAt(x);
            ShowPreview(x);
        };
        SeekSlider.MouseLeave += (_, _) =>
        {
            if (!_scrubbing) HidePreview();
        };
        SeekSlider.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            e.Handled = true;
            if (!_scrubbing || _vm == null) return;
            var ms = _vm.Timeline.Finish(Timeline.RailX(e.GetPosition(SeekSlider).X, SeekSlider.ActualWidth), SeekSlider.ActualWidth);
            _scrubbing = _vm.IsScrubbing = false;
            HidePreview();
            SeekSlider.ReleaseMouseCapture();
            if (ms.HasValue) _vm.SeekTo(ms.Value);
            Ping();
        }), true);
        SeekSlider.LostMouseCapture += (_, _) => CancelScrub();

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
        if (_vm != null)
        {
            CancelScrub();
            EndPress(false);
            _vm.PropertyChanged -= OnVmPropertyChanged;
        }
        _vm = vm;
        // Content hosted inside the VideoView overlay doesn't inherit our DataContext, so set it explicitly.
        Overlay.DataContext = vm;
        if (vm != null) vm.PropertyChanged += OnVmPropertyChanged;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm.PropertyChanged += OnVmPropertyChanged;
        _attached = true;
        _lastMouse = ScreenPointer();

        var owner = _vm;
        owner.CoverFrame -= CoverFrame;
        owner.CoverFrame += CoverFrame;
        owner.CaptionSurface -= AttachCaptionSurface;
        owner.CaptionSurface += AttachCaptionSurface;
        if (!owner.Engine.IsInitialized)
        {
            await owner.Engine.InitializeAsync(VantaPlayer.Playback.EngineConfig.FromSettings(_settings.Current));
            if (!_attached || _vm != owner) return;
        }
        bool engineOk = owner.PrepareEngine();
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
        _ = Dispatcher.BeginInvoke(() => { if (_attached) _vm?.OnViewReady(); }, DispatcherPriority.Background);
        // Do not animate the native video surface.
    }

    private void CoverFrame(ImageSource? image)
    {
        Still.Source = image;
        FrameCover.Visibility = image == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void AttachCaptionSurface(bool attach)
    {
        Video.MediaPlayer = attach ? _vm?.Engine.MediaPlayer : null;
    }

    private (Window Window, Rect Bounds, WindowState State, bool Pinned, double MinW, double MinH)? _mini;
    private void MiniClick(object sender, RoutedEventArgs e) => ToggleMini();
    private void DragMini(object sender, MouseButtonEventArgs e)
    {
        if (_mini is { } mini && Mouse.LeftButton == MouseButtonState.Pressed) mini.Window.DragMove();
    }

    internal void ToggleMini()
    {
        if (_mini != null) { RestoreMini(); return; }
        if (_vm == null || _vm.IsAudioOnly || Application.Current.MainWindow is not Window w) return;
        _vm.CloseFlyout();
        if (_window.IsFullscreen) _window.SetFullscreen(false);
        EndPress(false);
        CancelScrub();
        HidePreview();
        _mini = (w, w.WindowState == WindowState.Normal ? new Rect(w.Left,w.Top,w.Width,w.Height) : w.RestoreBounds,
                 w.WindowState,w.Topmost,w.MinWidth,w.MinHeight);
        w.WindowState = WindowState.Normal;
        w.MinWidth = 320;
        w.MinHeight = 180;
        w.Width = 448;
        w.Height = 252;
        w.Topmost = _settings.Current.PinMiniPlayer;
        StandardControls.Visibility = Visibility.Collapsed;
        MiniControls.Visibility = Visibility.Visible;
        MiniControls.Opacity = 0;
        Motion.FadeTo(MiniControls, 1, 125);
        ShowControls();
        Overlay.Focus();
    }

    private void RestoreMini()
    {
        if (_mini is not { } m) return;
        _mini = null;
        var w = m.Window;
        w.Topmost = m.Pinned;
        w.MinWidth = m.MinW;
        w.MinHeight = m.MinH;
        w.Left = m.Bounds.Left;
        w.Top = m.Bounds.Top;
        w.Width = m.Bounds.Width;
        w.Height = m.Bounds.Height;
        if (!_window.IsFullscreen) w.WindowState = m.State;
        MiniControls.Visibility = Visibility.Collapsed;
        StandardControls.Visibility = Visibility.Visible;
        ShowControls();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CancelScrub();
        EndPress(false);
        HidePreview(true);
        RestoreMini();
        _attached = false;
        if (_vm != null) { _vm.CaptionSurface -= AttachCaptionSurface; _vm.CoverFrame -= CoverFrame; }
        CoverFrame(null);
        _flashTimer.Stop();
        _jumpTimer.Stop();
        _hideTimer.Stop();
        Overlay.Cursor = null;
        if (_vm != null) _vm.PropertyChanged -= OnVmPropertyChanged;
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
            CancelScrub();
            _clickTimer.Stop();
            _vm?.OnFocusLost();
        }, DispatcherPriority.Background);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (Application.Current.MainWindow?.WindowState == WindowState.Minimized)
        {
            _clickTimer.Stop();
            CancelScrub();
            EndPress(false);
        }
        UpdateMaxIcon();
    }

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
            case nameof(PlayerViewModel.State):
                if (_vm?.State is VantaPlayer.Core.Models.PlaybackState.Opening or VantaPlayer.Core.Models.PlaybackState.Stopped or VantaPlayer.Core.Models.PlaybackState.Ended or VantaPlayer.Core.Models.PlaybackState.Error)
                    HidePreview(true);
                break;
            case nameof(PlayerViewModel.CurrentPath):
                if (_vm?.CurrentPath is string next && MediaFileTypes.IsAudio(next)) RestoreMini();
                HidePreview(true);
                goto case nameof(PlayerViewModel.IsFullscreen);
            case nameof(PlayerViewModel.ActiveFlyout) when _mini != null && _vm?.ActiveFlyout.Length > 0:
                RestoreMini(); UpdateFlyouts(false); break;
            case nameof(PlayerViewModel.IsFullscreen):
                CancelScrub();
                EndPress(false);
                _clickTimer.Stop();
                break;
            case nameof(PlayerViewModel.PositionMs):
            case nameof(PlayerViewModel.DurationMs):
                SyncSlider();
                break;
            case nameof(PlayerViewModel.SeekFeedback):
                _jumpTimer.Stop();
                if (Jump.Visibility != Visibility.Visible || Jump.Opacity < 1) Motion.Show(Jump, 90, 0);
                _jumpTimer.Start();
                break;
            case nameof(PlayerViewModel.ActiveFlyout):
                if (_vm!.ActiveFlyout != "") ShowControls(Intent.Menu);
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
                if (!_vm!.IsPlaying) { if (_holdFired) EndPress(false); ShowControls(Intent.Pause); }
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

    private double _previewAspect;
    private readonly FramePreview _frames = new();
    private void HidePreview(bool clear = false)
    {
        if (clear) _previewAspect = 0;
        _frames.Cancel(clear);
        PreviewFrame.Source = null;
        PreviewCard.Visibility = Visibility.Collapsed;
    }

    internal void ShowPreview(double x)
    {
        if (_vm?.CurrentPath is not string path || !_vm.CanSeek) return;
        long time = Timeline.At(x, SeekSlider.ActualWidth, _vm.DurationMs);
        PreviewTime.Text = TimeFormat.Format(time);
        Point pt = SeekSlider.TranslatePoint(new Point(x, 0), Overlay);
        Canvas.SetLeft(PreviewCard, Math.Clamp(pt.X - 93, 0, Math.Max(0, Overlay.ActualWidth - 186)));
        Canvas.SetTop(PreviewCard, Math.Max(0, pt.Y - 174));
        PreviewCard.Visibility = Visibility.Visible;
        if (_settings.Current.SeekPreviews && !_vm.IsAudioOnly)
        {
            if (_previewAspect == 0)
            {
                var (width, height) = _vm.Engine.GetVideoSize();
                if (width <= 0 || height <= 0) return;
                _previewAspect = (double)width / height;
            }
            _ = _frames.Request(path, time, frame => PreviewFrame.Source = frame, _previewAspect);
        }
    }

    private void PreviewAt(double x)
    {
        if (_vm == null) return;
        long ms = _vm.Timeline.Preview(x, SeekSlider.ActualWidth);
        SeekSlider.Value = ms;
        _vm.PreviewScrub(ms);
    }

    private void CancelScrub()
    {
        if (!_scrubbing) return;
        HidePreview();
        _scrubbing = false;
        if (_vm != null)
        {
            _vm.Timeline.Reset();
            _vm.IsScrubbing = false;
            _vm.PreviewScrub(_vm.PositionMs);
        }
        SeekSlider.ReleaseMouseCapture();
        SyncSlider();
    }

    private async void CaptionClick(object sender, RoutedEventArgs e)
    {
        if (_vm == null) return;
        string? option = (sender as Button)?.Tag?.ToString();
        if (option is "up" or "down" or "outline")
        {
            try { await _vm.AdjustCaptionStyle(option); }
            catch (Exception ex) { Log.Warn("Changing subtitle style", ex); _vm?.Toast("Could not reload subtitles"); }
        }
        else if (int.TryParse(option, out var delta))
        {
            try { await _vm.ResizeCaptions(delta); }
            catch (Exception ex) { Log.Warn("Resizing subtitles", ex); _vm?.Toast("Could not reload subtitles"); }
        }
        else
        {
            var sp = ((App)Application.Current).Services;
            sp.GetRequiredService<SettingsViewModel>().Category = "Subtitles";
            sp.GetRequiredService<Navigator>().GoTo(Screen.Settings);
        }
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
            flyout.IsHitTestVisible = true;
            Motion.Show(flyout, 125, 3);
        }
        else if (flyout.Visibility == Visibility.Visible)
        {
            flyout.IsHitTestVisible = false;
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
        _flashTimer.Stop();
        _flashTimer.Start();
    }

    // ================================================================ auto-hide controls

    private void Ping() => _lastActivity = DateTime.UtcNow;

    private void ShowControls(Intent reason = Intent.Transport, bool edge = false)
    {
        if (!OverlayPolicy.Reveal(reason, _vm?.IsFullscreen == true, edge, _settings.Current.RevealAnywhere, _pressing || _holdFired)) return;
        Ping();
        if (!ControlsLayer.IsHitTestVisible)
        {
            ControlsLayer.IsHitTestVisible = true;
            Motion.FadeTo(ControlsLayer, 1, 120);
        }
        Overlay.Cursor = null;
    }

    private void HideControls()
    {
        if (!_controlsVisible) return;
        if (ControlsLayer.IsKeyboardFocusWithin) Overlay.Focus();
        HidePreview();
        ControlsLayer.IsHitTestVisible = false;
        Motion.FadeTo(ControlsLayer, 0, 145);
        Overlay.Cursor = Cursors.None;
    }

    private void OnHideTick(object? sender, EventArgs e)
    {
        if (!_attached || _vm == null || !_controlsVisible) return;
        bool keepVisible = !_vm.IsPlaying || _vm.IsAudioOnly || _vm.HasError || !string.IsNullOrEmpty(_vm.ActiveFlyout)
                           || (ControlsLayer.IsKeyboardFocusWithin && KeyboardNavigation.GetIsTabStop(Keyboard.FocusedElement as DependencyObject ?? Overlay) && _tabNavigation) || _scrubbing || Mouse.Captured is Slider;
        if (keepVisible) { Ping(); return; }
        if ((DateTime.UtcNow - _lastActivity).TotalSeconds >= _settings.Current.AutoHideSeconds) HideControls();
    }

    private void Overlay_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(Overlay);
        var screen = ScreenPointer();
        if (e.LeftButton == MouseButtonState.Pressed && !_scrubbing)
        {
            if (_pressing && !_holdFired && (Math.Abs(p.X - _pressOrigin.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(p.Y - _pressOrigin.Y) > SystemParameters.MinimumVerticalDragDistance)) EndPress(false);
            return;
        }
        // Ignore tiny jitter and synthetic moves caused by layout changes.
        if (!Timeline.Reveal(_pressing, _holdFired, screen.X - _lastMouse.X, screen.Y - _lastMouse.Y)) return;
        _lastMouse = screen;
        ShowControls(Intent.Pointer, p.Y >= Overlay.ActualHeight - 86);
    }

    // ================================================================ mouse: click, double-click, press-and-hold

    private void Surface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm == null) return;
        _pressOrigin = e.GetPosition(Overlay);
        _lastMouse = ScreenPointer();
        Overlay.Focus();

        if (!string.IsNullOrEmpty(_vm.ActiveFlyout))
        {
            // Clicking the picture closes an open menu and nothing else.
            _vm.CloseFlyout();
            _ignoreUp = true;
            return;
        }
        if (e.ClickCount % 2 == 0 && _clickTimer.IsEnabled)
        {
            _clickTimer.Stop();
            _ignoreUp = true;
            if (_mini != null) RestoreMini(); else _window.ToggleFullscreen();
            return;
        }

        _clickTimer.Stop();
        if (_scrubbing || _vm.IsScrubbing) return;
        _pressing = true;
        _holdFired = false;
        _ignoreUp = false;
        if (!Surface.CaptureMouse()) { _pressing = false; return; }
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
        if (wasPressing && Overlay.IsLoaded) _lastMouse = ScreenPointer();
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
            _clickTimer.Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime());
            _clickTimer.Start();
        }
    }

    private void Overlay_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_vm == null) return;
        _vm.StepVolume(e.Delta > 0 ? 5 : -5);
        e.Handled = true;
    }

    // ================================================================ keyboard and drop

    private void Overlay_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_mini != null && e.Key is Key.Escape or Key.F)
        { RestoreMini(); e.Handled = true; return; }
        if (e.Key == Key.Tab) { _tabNavigation = true; ShowControls(Intent.Navigate); return; }
        if (e.Key == Key.Escape && _vm?.ActiveFlyout.Length > 0)
        { _vm.CloseFlyout(); Overlay.Focus(); e.Handled = true; return; }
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
