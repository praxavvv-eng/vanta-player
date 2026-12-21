using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Services;
using VantaPlayer.Data;
using VantaPlayer.Desktop.Controls;
using VantaPlayer.Desktop.Services;
using VantaPlayer.Desktop.ViewModels;
using VantaPlayer.Playback;

namespace VantaPlayer.Desktop;

public partial class App : Application
{
    public IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppPaths.EnsureCreated();
        Log.Init(AppPaths.LogDir);
        Log.Info("Aven Video Player starting. OS: " + Environment.OSVersion + ", 64-bit process: " + Environment.Is64BitProcess);

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            args.Handled = true;
            RecoverFromCrash();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("Fatal exception", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) => { Log.Warn("Unobserved task exception", args.Exception); args.SetObserved(); };

        try
        {
            Services = BuildServices();
            var settings = Services.GetRequiredService<SettingsService>();
            ThemeService.ApplyAccent(settings.Current.AccentColor);
            Motion.Level = settings.Current.Animations;

            // Start loading the native playback engine in the background so the first video opens quickly.
            var engine = Services.GetRequiredService<VlcEngine>();
            _ = engine.InitializeAsync(EngineConfigFrom(settings));

            var window = new MainWindow(
                Services.GetRequiredService<MainViewModel>(),
                Services.GetRequiredService<WindowService>(),
                Services.GetRequiredService<ShortcutRouter>(),
                Services.GetRequiredService<MediaOpener>(),
                Services.GetRequiredService<DialogService>());
            MainWindow = window;
            window.Show();
#if VANTA_SMOKE
            RunPlaybackCheck(window);
#endif

            // A video passed on the command line (file association, "Open with", drag onto the exe).
            var args = e.Args.Where(a => File.Exists(a) || Directory.Exists(a)).ToList();
            if (args.Count > 0)
                _ = Dispatcher.BeginInvoke(() => _ = Services.GetRequiredService<MediaOpener>().OpenPathsAsync(args),
                    System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            Log.Error("Startup failed", ex);
            MessageBox.Show(
                "Aven Video Player couldn't start.\n\nPlease try again. If the problem continues, reinstall the app.\nDetails were saved in:\n" + AppPaths.LogDir,
                "Aven Video Player", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static EngineConfig EngineConfigFrom(SettingsService s) => EngineConfig.FromSettings(s.Current);

    private static IServiceProvider BuildServices()
    {
        var sc = new ServiceCollection();

        // Data
        sc.AddSingleton(_ => SqliteDatabase.Open(AppPaths.DatabasePath));
        sc.AddSingleton<LibraryRepository>();
        sc.AddSingleton<PlaylistRepository>();
        sc.AddSingleton<SettingsRepository>();

        // Services
        sc.AddSingleton<SettingsService>();
        sc.AddSingleton<Navigator>();
        sc.AddSingleton<WindowService>();
        sc.AddSingleton<DialogService>();
        sc.AddSingleton<VlcEngine>();
        sc.AddSingleton<MediaOpener>();
        sc.AddSingleton<ShortcutRouter>();

        // View-models
        sc.AddSingleton<PlayerViewModel>();
        sc.AddSingleton<HomeViewModel>();
        sc.AddSingleton<SettingsViewModel>();
        sc.AddSingleton<MainViewModel>();

        return sc.BuildServiceProvider();
    }

    /// <summary>After an unexpected error: go back to the home screen so the app stays usable.</summary>
    private void RecoverFromCrash()
    {
        try
        {
            var nav = Services?.GetService<Navigator>();
            var dialogs = Services?.GetService<DialogService>();
            if (nav == null) return;
            bool wasPlayer = nav.Current == Screen.Player;
            Services?.GetService<PlayerViewModel>()?.OnFocusLost();
            nav.GoTo(Screen.Home);
            dialogs?.ShowToast(wasPlayer ? "Something went wrong with that video." : "Something went wrong. Aven Video Player recovered.");
        }
        catch (Exception ex)
        {
            Log.Error("Recovery failed", ex);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Services?.GetService<PlayerViewModel>()?.Dispose();   // saves progress, releases LibVLC
            Services?.GetService<SettingsService>()?.Flush();
            Services?.GetService<SqliteDatabase>()?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn("Cleanup on exit failed", ex);
        }
        Log.Info("Aven Video Player exited");
        base.OnExit(e);
    }
}
