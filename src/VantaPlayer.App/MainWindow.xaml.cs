using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Desktop.Controls;
using VantaPlayer.Desktop.Services;
using VantaPlayer.Desktop.ViewModels;

namespace VantaPlayer.Desktop;

public partial class MainWindow : Window, IWindowHost
{
    private readonly MainViewModel _vm;
    private readonly WindowService _windowService;
    private readonly ShortcutRouter _router;
    private readonly MediaOpener _opener;
    private readonly DialogService _dialogs;
    private readonly WindowChrome _chrome;

    private bool _isFullscreen;
    private WindowState _stateBeforeFullscreen = WindowState.Normal;
    private Rect? _boundsBeforeFullscreen;

    public MainWindow(MainViewModel vm, WindowService windowService, ShortcutRouter router, MediaOpener opener, DialogService dialogs)
    {
        _vm = vm;
        _windowService = windowService;
        _router = router;
        _opener = opener;
        _dialogs = dialogs;

        // Custom caption with native resize, snapping and shadows kept by WindowChrome.
        _chrome = new WindowChrome
        {
            CaptionHeight = 44,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        };
        WindowChrome.SetWindowChrome(this, _chrome);

        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        DataContext = vm;
        _windowService.Attach(this);
        Loaded += (_, _) => FitWorkArea();

        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => ToggleMaximize();
        CloseButton.Click += (_, _) => Close();

        StateChanged += (_, _) => { UpdateMaximizeIcon(); FitWorkArea(); };
        SizeChanged += (_, _) => FitWorkArea();
        LocationChanged += (_, _) => FitWorkArea();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(FitWorkArea);
        vm.PropertyChanged += OnMainVmChanged;
        dialogs.PropertyChanged += OnDialogsChanged;

        PreviewKeyDown += OnPreviewKeyDown;
        DragEnter += OnDragEnter;
        DragOver += OnDragOver;
        DragLeave += (_, _) => DropOverlay.Visibility = Visibility.Collapsed;
        Drop += OnDrop;
        Deactivated += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (!WindowService.IsAppActive()) _vm.Player.OnFocusLost();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    // ================================================================ title bar state

    private void OnMainVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ShowTitleBar) && !_isFullscreen)
            _chrome.CaptionHeight = _vm.ShowTitleBar ? 44 : 0;
    }

    // A maximized WindowChrome client can extend under the invisible resize frame.
    // Keep the separate native video and overlay HWNDs inside this monitor's work area.
    private void FitWorkArea()
    {
        if (Root == null || !IsLoaded) return;
        var margin = new Thickness();
        if (!_isFullscreen && WindowState == WindowState.Maximized && ActualWidth > 0 && ActualHeight > 0)
        {
            var monitor = MonitorFromWindow(new WindowInteropHelper(this).Handle, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var work = info.rcWork;
                var start = PointFromScreen(new Point(work.left, work.top));
                var end = PointFromScreen(new Point(work.right, work.bottom));
                if (end.X > 0 && end.Y > 0 && start.X < ActualWidth && start.Y < ActualHeight)
                    margin = new Thickness(Math.Max(0, start.X), Math.Max(0, start.Y),
                        Math.Max(0, ActualWidth - end.X), Math.Max(0, ActualHeight - end.Y));
            }
        }
        if (Root.Margin != margin) Root.Margin = margin;
    }

    private void UpdateMaximizeIcon()
    {
        MaxIcon.Data = (System.Windows.Media.Geometry?)TryFindResource(WindowState == WindowState.Maximized ? "Icon.Restore" : "Icon.Maximize");
    }

    private void OnDialogsChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DialogService.IsOpen):
                if (_dialogs.IsOpen)
                {
                    Motion.Show(DialogLayer, 160, 6);
                    if (_dialogs.ShowInput)
                        Dispatcher.BeginInvoke(() => { DialogInput.Focus(); DialogInput.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Background);
                }
                else Motion.Hide(DialogLayer, 120);
                break;
            case nameof(DialogService.ToastVisible):
                if (_dialogs.ToastVisible) Motion.Show(ToastPill, 170, 8); else Motion.Hide(ToastPill, 200);
                break;
        }
    }

    // ================================================================ keyboard and drag/drop

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_dialogs.IsOpen)
        {
            if (e.Key == Key.Escape && _dialogs.ShowCancel) { _dialogs.CancelCommand.Execute(null); e.Handled = true; }
            else if (e.Key == Key.Enter) { _dialogs.AcceptCommand.Execute(null); e.Handled = true; }
            return;
        }
        bool capturing = _vm.CurrentView is SettingsViewModel s && s.IsCapturingShortcut;
        if (_router.HandleKey(e, capturing)) e.Handled = true;
    }

    private static bool HasFiles(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop);

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        if (!HasFiles(e)) return;
        e.Effects = DragDropEffects.Copy;
        if (!_vm.IsPlayerScreen && !_dialogs.IsOpen) Motion.Show(DropOverlay, 120, 0);
        e.Handled = true;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (_dialogs.IsOpen) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            try { await _opener.OpenPathsAsync(files); }
            catch (Exception ex) { Log.Warn("Drop failed", ex); }
        }
    }

    // ================================================================ IWindowHost

    public bool IsFullscreen => _isFullscreen;

    public void Minimize() => WindowState = WindowState.Minimized;

    public void CloseWindow() => Close();

    public void ToggleMaximize()
    {
        if (_isFullscreen) return;
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    public void DragWindow()
    {
        try
        {
            if (!_isFullscreen && Mouse.LeftButton == MouseButtonState.Pressed) DragMove();
        }
        catch (InvalidOperationException)
        {
            // Button already released: nothing to drag.
        }
    }

    /// <summary>
    /// True fullscreen on the monitor the window is on: no frame, covers the taskbar. The window is placed with
    /// SetWindowPos using the monitor's rectangle in virtual-screen pixels, so monitors to the left of or above the
    /// primary one (negative coordinates), different DPI settings and multi-monitor layouts all work the same way.
    /// The previous position and state are restored when leaving fullscreen.
    /// </summary>
    public void SetFullscreen(bool on)
    {
        if (on == _isFullscreen) return;
        _vm.Player.EndHold();
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (on)
            {
                _stateBeforeFullscreen = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
                _boundsBeforeFullscreen = WindowState == WindowState.Maximized
                    ? RestoreBounds
                    : new Rect(Left, Top, Width, Height);

                // Find the monitor BEFORE changing anything, while the window is still where the user put it.
                var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
                    throw new InvalidOperationException("The monitor under the window could not be determined.");

                _isFullscreen = true;
                WindowChrome.SetWindowChrome(this, null);
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Normal;   // sized by hand below; "maximised" would stop at the taskbar

                int width = info.rcMonitor.right - info.rcMonitor.left;
                int height = info.rcMonitor.bottom - info.rcMonitor.top;
                if (!SetWindowPos(hwnd, IntPtr.Zero, info.rcMonitor.left, info.rcMonitor.top, width, height,
                                  SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED))
                    throw new InvalidOperationException("The window could not be resized to the monitor.");
            }
            else
            {
                _isFullscreen = false;
                WindowChrome.SetWindowChrome(this, _chrome);
                ResizeMode = ResizeMode.CanResize;
                _chrome.CaptionHeight = _vm.ShowTitleBar ? 44 : 0;
                WindowState = WindowState.Normal;
                if (_boundsBeforeFullscreen is Rect b && b.Width > 0 && b.Height > 0)
                {
                    Left = b.Left;
                    Top = b.Top;
                    Width = b.Width;
                    Height = b.Height;
                }
                if (_stateBeforeFullscreen == WindowState.Maximized) WindowState = WindowState.Maximized;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Switching fullscreen failed", ex);
            _isFullscreen = false;
            try
            {
                WindowChrome.SetWindowChrome(this, _chrome);
                ResizeMode = ResizeMode.CanResize;
                WindowState = WindowState.Normal;
            }
            catch { }
        }
        _windowService.RaiseFullscreenChanged(_isFullscreen);
        UpdateMaximizeIcon();
    }

    // ================================================================ native helpers

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
