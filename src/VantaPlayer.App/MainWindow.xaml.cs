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
        DataContext = vm;
        _windowService.Attach(this);

        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => ToggleMaximize();
        CloseButton.Click += (_, _) => Close();

        StateChanged += (_, _) => UpdateMaximizeIcon();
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
        SourceInitialized += (_, _) =>
        {
            var source = (HwndSource)PresentationSource.FromVisual(this);
            source.AddHook(WndProc);
        };
    }

    // ================================================================ title bar state

    private void OnMainVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ShowTitleBar) && !_isFullscreen)
            _chrome.CaptionHeight = _vm.ShowTitleBar ? 44 : 0;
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
    /// True fullscreen: no frame, covers the taskbar. The chrome is removed while fullscreen and restored afterwards;
    /// WM_GETMINMAXINFO is overridden so the maximised size is the whole monitor, not just the work area.
    /// </summary>
    public void SetFullscreen(bool on)
    {
        if (on == _isFullscreen) return;
        try
        {
            if (on)
            {
                _stateBeforeFullscreen = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
                _isFullscreen = true;
                WindowChrome.SetWindowChrome(this, null);
                ResizeMode = ResizeMode.NoResize;
                if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
                WindowState = WindowState.Maximized;
            }
            else
            {
                _isFullscreen = false;
                WindowState = WindowState.Normal;
                WindowChrome.SetWindowChrome(this, _chrome);
                ResizeMode = ResizeMode.CanResize;
                _chrome.CaptionHeight = _vm.ShowTitleBar ? 44 : 0;
                WindowState = _stateBeforeFullscreen;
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

    // ================================================================ native fullscreen sizing

    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO && _isFullscreen)
        {
            try
            {
                var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
                var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
                {
                    mmi.ptMaxPosition.x = 0;
                    mmi.ptMaxPosition.y = 0;
                    mmi.ptMaxSize.x = info.rcMonitor.right - info.rcMonitor.left;
                    mmi.ptMaxSize.y = info.rcMonitor.bottom - info.rcMonitor.top;
                    mmi.ptMaxTrackSize = mmi.ptMaxSize;
                    Marshal.StructureToPtr(mmi, lParam, true);
                    handled = true;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Fullscreen sizing hook failed", ex);
            }
        }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x; public int y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }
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
}
