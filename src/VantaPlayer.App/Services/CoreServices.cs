using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VantaPlayer.Core.Input;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Mvvm;
using VantaPlayer.Data;

namespace VantaPlayer.Desktop.Services;

public enum Screen { Home, Player, Settings }

/// <summary>Knows which of the three screens is showing.</summary>
public sealed class Navigator
{
    public Screen Current { get; private set; } = Screen.Home;
    public Screen Previous { get; private set; } = Screen.Home;
    public event Action<Screen>? Changed;

    public void GoTo(Screen screen)
    {
        if (screen == Current) return;
        Previous = Current;
        Current = screen;
        Changed?.Invoke(screen);
    }
}

/// <summary>Holds the live settings and shortcut map, and saves changes a moment after the last edit.</summary>
public sealed class SettingsService
{
    private readonly SettingsRepository _repo;
    private Task _pendingSave = Task.CompletedTask;
    private readonly DispatcherTimer _saveTimer;

    public AppSettings Current { get; }
    public ShortcutMap Shortcuts { get; private set; }
    public event Action? Changed;

    public SettingsService(SettingsRepository repo)
    {
        _repo = repo;
        Current = repo.Load();
        Sanitize(Current);
        // V4 serialized false even when the option was never touched. Migrate just this
        // obsolete default once. Subsequent explicit choices always survive a restart.
        if (Current.PointerDefaultsVersion < 5)
        {
            Current.PointerDefaultsVersion = 5;
            Current.RevealAnywhere = true;
        }
        Shortcuts = ShortcutMap.FromOverrides(Current.Shortcuts);
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop();
            var snapshot = SettingsRepository.Snapshot(Current);
            _pendingSave = _pendingSave.ContinueWith(_ => _repo.SaveSnapshot(snapshot), TaskScheduler.Default); };
    }

    public void NotifyChanged()
    {
        Changed?.Invoke();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveShortcuts()
    {
        Current.Shortcuts = Shortcuts.ToOverrides();
        NotifyChanged();
    }

    public void ResetShortcuts()
    {
        Shortcuts.ResetAll();
        SaveShortcuts();
    }

    public void Flush()
    {
        _saveTimer.Stop();
        _pendingSave.GetAwaiter().GetResult();
        _repo.Save(Current);
    }

    /// <summary>Keeps hand-edited or corrupt values inside sensible limits.</summary>
    private static void Sanitize(AppSettings s)
    {
        s.DefaultSpeed = Math.Clamp(s.DefaultSpeed, 0.25, 4.0);
        s.HoldSpeed = Math.Clamp(s.HoldSpeed, 1.1, 4.0);
        s.SeekSeconds = Math.Clamp(s.SeekSeconds, 1, 60);
        s.HoldThresholdMs = Math.Clamp(s.HoldThresholdMs, 120, 800);
        s.DefaultVolume = Math.Clamp(s.DefaultVolume, 0, 100);
        s.LastVolume = Math.Clamp(s.LastVolume, 0, 100);
        s.AutoHideSeconds = Math.Clamp(s.AutoHideSeconds, 1.0, 10.0);
        s.SubtitleSizePercent = Math.Clamp(s.SubtitleSizePercent, 50, 300);
        s.SubtitleOutlineThickness = Math.Clamp(s.SubtitleOutlineThickness, 0, 3);
        s.SubtitleBackgroundOpacity = Math.Clamp(s.SubtitleBackgroundOpacity, 0, 100);
        s.SubtitleBottomMargin = Math.Clamp(s.SubtitleBottomMargin, -200, 400);
        s.CompletedThresholdPercent = Math.Clamp(s.CompletedThresholdPercent, 50, 100);
        s.Shortcuts ??= new Dictionary<string, string>();
    }
}

/// <summary>Applies the accent colour to the shared brushes.</summary>
public static class ThemeService
{
    public static void ApplyAccent(string hex)
    {
        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(hex); }
        catch { color = Color.FromRgb(0xD8, 0xDC, 0xE6); }

        var res = Application.Current.Resources;
        res["AccentBrush"] = new SolidColorBrush(color);
        res["AccentSoftBrush"] = new SolidColorBrush(Color.FromArgb(0x33, color.R, color.G, color.B));
        double luminance = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;
        res["OnAccentBrush"] = new SolidColorBrush(luminance > 0.55 ? Color.FromRgb(0x0A, 0x0A, 0x0C) : Colors.White);
    }
}

/// <summary>Converts WPF key events into <see cref="Gesture"/>s.</summary>
public static class KeyNames
{
    public static string? ToName(Key key)
    {
        switch (key)
        {
            case Key.OemOpenBrackets: return "[";
            case Key.OemCloseBrackets: return "]";
            case Key.OemComma: return ",";
            case Key.OemPeriod: return ".";
            case Key.OemMinus: return "-";
            case Key.OemPlus: return "=";
            case Key.Space: return "Space";
            case Key.Escape: return "Escape";
            case Key.Return: return "Enter";
            case Key.LeftCtrl:
            case Key.RightCtrl:
            case Key.LeftShift:
            case Key.RightShift:
            case Key.LeftAlt:
            case Key.RightAlt:
            case Key.LWin:
            case Key.RWin:
            case Key.System:
            case Key.ImeProcessed:
            case Key.None:
                return null;
        }
        if (key >= Key.D0 && key <= Key.D9) return ((int)key - (int)Key.D0).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9) return ((int)key - (int)Key.NumPad0).ToString();
        return key.ToString();
    }

    public static Gesture? FromEvent(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.ImeProcessed) key = e.ImeProcessedKey;
        var name = ToName(key);
        if (name == null) return null;
        var m = Keyboard.Modifiers;
        return Gesture.Create(name, m.HasFlag(ModifierKeys.Control), m.HasFlag(ModifierKeys.Shift), m.HasFlag(ModifierKeys.Alt));
    }
}

public interface IWindowHost
{
    bool IsFullscreen { get; }
    void SetFullscreen(bool on);
    void Minimize();
    void ToggleMaximize();
    void CloseWindow();
    void DragWindow();
}

/// <summary>Lets view-models ask the main window to go fullscreen, minimise, and so on.</summary>
public sealed class WindowService
{
    private IWindowHost? _host;

    public bool IsFullscreen => _host?.IsFullscreen ?? false;
    public event Action<bool>? FullscreenChanged;

    public void Attach(IWindowHost host) => _host = host;
    public void SetFullscreen(bool on) => _host?.SetFullscreen(on);
    public void ToggleFullscreen() => _host?.SetFullscreen(!IsFullscreen);
    public void Minimize() => _host?.Minimize();
    public void ToggleMaximize() => _host?.ToggleMaximize();
    public void CloseWindow() => _host?.CloseWindow();
    public void DragWindow() => _host?.DragWindow();
    public void RaiseFullscreenChanged(bool on) => FullscreenChanged?.Invoke(on);

    /// <summary>
    /// True when any Aven Video Player window has focus. The video overlay is a separate window, so clicking the picture
    /// "deactivates" the main window even though the app is still in front; only a real loss of focus counts.
    /// </summary>
    public static bool IsAppActive()
    {
        foreach (Window w in Application.Current.Windows)
            if (w.IsActive) return true;
        return false;
    }
}

/// <summary>In-window modal dialogs, toasts and native file pickers (used on Home and Settings).</summary>
public sealed class DialogService : ObservableObject
{
    private TaskCompletionSource<bool>? _pending;
    private readonly DispatcherTimer _toastTimer;
    private bool _isOpen, _showInput, _showCancel = true;
    private string _title = "", _message = "", _inputText = "", _primaryText = "OK";
    private string _toastText = "";
    private bool _toastVisible;

    public DialogService()
    {
        AcceptCommand = new ViewModels.RelayCommand(() => Complete(true));
        CancelCommand = new ViewModels.RelayCommand(() => Complete(false));
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); ToastVisible = false; };
    }

    public ICommand AcceptCommand { get; }
    public ICommand CancelCommand { get; }

    public bool IsOpen { get => _isOpen; private set => Set(ref _isOpen, value); }
    public bool ShowInput { get => _showInput; private set => Set(ref _showInput, value); }
    public bool ShowCancel { get => _showCancel; private set => Set(ref _showCancel, value); }
    public string Title { get => _title; private set => Set(ref _title, value); }
    public string Message { get => _message; private set => Set(ref _message, value); }
    public string PrimaryText { get => _primaryText; private set => Set(ref _primaryText, value); }
    public string InputText { get => _inputText; set => Set(ref _inputText, value); }
    public string ToastText { get => _toastText; private set => Set(ref _toastText, value); }
    public bool ToastVisible { get => _toastVisible; private set => Set(ref _toastVisible, value); }

    public Task<bool> ConfirmAsync(string title, string message, string primary = "Confirm")
        => ShowAsync(title, message, primary, true, false, "");

    public Task ShowMessageAsync(string title, string message)
        => ShowAsync(title, message, "OK", false, false, "");

    public async Task<string?> PromptAsync(string title, string message, string initial, string primary = "Save")
    {
        bool ok = await ShowAsync(title, message, primary, true, true, initial);
        return ok && !string.IsNullOrWhiteSpace(InputText) ? InputText.Trim() : null;
    }

    private Task<bool> ShowAsync(string title, string message, string primary, bool showCancel, bool showInput, string initial)
    {
        _pending?.TrySetResult(false);
        _pending = new TaskCompletionSource<bool>();
        Title = title;
        Message = message;
        PrimaryText = primary;
        ShowCancel = showCancel;
        ShowInput = showInput;
        InputText = initial;
        IsOpen = true;
        return _pending.Task;
    }

    private void Complete(bool result)
    {
        IsOpen = false;
        var p = _pending;
        _pending = null;
        p?.TrySetResult(result);
    }

    public void ShowToast(string text)
    {
        ToastText = text;
        ToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    // ---- native pickers ----
    public string[] PickMedia()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open video or audio",
            Filter = VantaPlayer.Core.Services.MediaFileTypes.MediaDialogFilter,
            Multiselect = true,
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileNames : Array.Empty<string>();
    }

    public string? PickFolder(string? initial)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Open folder with videos" };
        if (!string.IsNullOrEmpty(initial) && System.IO.Directory.Exists(initial)) dlg.InitialDirectory = initial;
        return dlg.ShowDialog() == true ? dlg.FolderName : null;
    }

    public string? PickSubtitle()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Load subtitle file",
            Filter = VantaPlayer.Core.Services.MediaFileTypes.SubtitleDialogFilter,
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PickAudio()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Load audio file",
            Filter = VantaPlayer.Core.Services.MediaFileTypes.AudioDialogFilter,
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }
}
