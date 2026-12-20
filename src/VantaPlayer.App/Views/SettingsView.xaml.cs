using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using VantaPlayer.Desktop.Controls;
using VantaPlayer.Desktop.Services;
using VantaPlayer.Desktop.ViewModels;

namespace VantaPlayer.Desktop.Views;

public partial class SettingsView : UserControl
{
    private SettingsViewModel? _vm;

    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
            _vm = DataContext as SettingsViewModel;
            if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        };
        Loaded += (_, _) =>
        {
            if (_vm != null) { _vm.PropertyChanged -= OnVmChanged; _vm.PropertyChanged += OnVmChanged; }
            Motion.EnterScreen(this);
            _vm?.OnShown();
        };
        Unloaded += (_, _) => { if (_vm != null) _vm.PropertyChanged -= OnVmChanged; };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsViewModel.Category) || _vm == null) return;
        FrameworkElement? section = _vm.Category switch
        {
            "Playback" => SecPlayback,
            "Subtitles" => SecSubtitles,
            "Audio" => SecAudio,
            "Appearance" => SecAppearance,
            "Keyboard" => SecKeyboard,
            "Application" => SecApplication,
            _ => null
        };
        CategoryScroll.ScrollToTop();
        if (_vm.IsCapturingShortcut) _vm.CompleteCapture(null, true);
        if (section != null) Motion.Show(section, 125, 3);
    }

    /// <summary>While a shortcut row is waiting for a key, the next key press is recorded instead of acted on.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm == null || !_vm.IsCapturingShortcut) return;
        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            _vm.CompleteCapture(null, true);
            return;
        }
        var gesture = KeyNames.FromEvent(e);
        if (gesture != null) _vm.CompleteCapture(gesture, false); // modifier-only presses are ignored
    }
}
