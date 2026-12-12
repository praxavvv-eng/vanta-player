using VantaPlayer.Desktop.Services;

namespace VantaPlayer.Desktop.ViewModels;

/// <summary>Chooses which of the three screens is shown.</summary>
public sealed class MainViewModel : ViewModelBase
{
    private readonly Navigator _nav;
    private readonly HomeViewModel _home;
    private readonly PlayerViewModel _player;
    private readonly SettingsViewModel _settings;
    private object _currentView;

    public MainViewModel(Navigator nav, HomeViewModel home, PlayerViewModel player, SettingsViewModel settings,
                         DialogService dialogs, WindowService window)
    {
        _nav = nav;
        _home = home;
        _player = player;
        _settings = settings;
        Dialogs = dialogs;
        Window = window;
        _currentView = home;
        _nav.Changed += _ => Refresh();
    }

    public DialogService Dialogs { get; }
    public WindowService Window { get; }
    public PlayerViewModel Player => _player;
    public HomeViewModel Home => _home;

    public object CurrentView { get => _currentView; private set => Set(ref _currentView, value); }
    public bool IsPlayerScreen => _nav.Current == Screen.Player;
    public bool ShowTitleBar => _nav.Current != Screen.Player;

    private void Refresh()
    {
        CurrentView = _nav.Current switch
        {
            Screen.Player => _player,
            Screen.Settings => _settings,
            _ => _home
        };
        OnPropertyChanged(nameof(IsPlayerScreen));
        OnPropertyChanged(nameof(ShowTitleBar));
    }
}
