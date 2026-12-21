using System.IO;
using System.Windows.Input;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Input;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Mvvm;
using VantaPlayer.Core.Services;
using VantaPlayer.Data;
using VantaPlayer.Desktop.ViewModels;

namespace VantaPlayer.Desktop.Services;

/// <summary>Turns "the user chose this" (dialog, drag and drop, command line, library) into a playback queue.</summary>
public sealed class MediaOpener : ObservableObject
{
    private readonly PlayerViewModel _player;
    private readonly LibraryRepository _library;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly Navigator _nav;
    private CancellationTokenSource? _scanCts;
    private int _request;
    private bool _isScanning;
    private int _scanCount;

    public MediaOpener(PlayerViewModel player, LibraryRepository library, SettingsService settings,
                       DialogService dialogs, Navigator nav)
    {
        _player = player;
        _library = library;
        _settings = settings;
        _dialogs = dialogs;
        _nav = nav;
        CancelScanCommand = new RelayCommand(() => _scanCts?.Cancel());
    }

    public ICommand CancelScanCommand { get; }
    public bool IsScanning { get => _isScanning; private set => Set(ref _isScanning, value); }
    public int ScanCount { get => _scanCount; private set => Set(ref _scanCount, value); }

    public async Task PromptOpenFilesAsync()
    {
        var files = _dialogs.PickMedia();
        if (files.Length > 0) await OpenPathsAsync(files);
    }

    public async Task PromptOpenFolderAsync()
    {
        var folder = _dialogs.PickFolder(_settings.Current.LastFolder);
        if (folder != null) await OpenFolderAsync(folder);
    }

    /// <summary>Handles anything the user hands us: videos, a folder or a subtitle file.</summary>
    public async Task OpenPathsAsync(IReadOnlyList<string> paths)
    {
        try
        {
            int request = ++_request;
            var dirs = paths.Where(Directory.Exists).ToList();
            if (dirs.Count > 0)
            {
                await OpenFolderAsync(dirs[0]);
                return;
            }

            var media = paths.Where(p => File.Exists(p) && MediaFileTypes.IsPlayableMedia(p)).ToList();
            var subs = paths.Where(p => File.Exists(p) && MediaFileTypes.IsSubtitle(p)).ToList();

            if (media.Count == 0 && subs.Count > 0)
            {
                if (_nav.Current == Screen.Player && _player.HasMedia) _player.LoadSubtitleFile(subs[0]);
                else Notify("Open a video first, then drop the subtitle file onto it.");
                return;
            }
            if (media.Count == 0)
            {
                Notify("That file type isn't supported.");
                return;
            }

            if (media.Count == 1 && _settings.Current.QueueFolderSiblings)
            {
                // Next / Previous move through files of the same kind: tracks for a song, episodes for a video.
                var siblings = await Task.Run(() => FolderScanner.ListSiblings(media[0]));
                int idx = siblings.FindIndex(s => string.Equals(s, media[0], StringComparison.OrdinalIgnoreCase));
                if (request != _request) return;
                if (idx < 0) PlayQueue(media, 0, subs);
                else PlayQueue(siblings, idx, subs);
            }
            else
            {
                PlayQueue(EpisodeParser.Sort(media), 0, subs);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Opening files failed", ex);
            Notify("Those files couldn't be opened.");
        }
    }

    public async Task OpenFolderAsync(string folder)
    {
        if (IsScanning) return;
        int request = ++_request;
        _settings.Current.LastFolder = folder;
        _settings.NotifyChanged();

        _scanCts = new CancellationTokenSource();
        IsScanning = true;
        ScanCount = 0;
        try
        {
            var progress = new Progress<int>(n => ScanCount = n);
            bool recursive = _settings.Current.ScanSubfolders;
            var token = _scanCts.Token;
            var files = await Task.Run(() => FolderScanner.Scan(folder, recursive, token, progress, MediaScope.All), token);

            if (files.Count == 0)
            {
                Notify("No videos or audio files were found in that folder.");
                return;
            }

            await Task.Run(() => _library.AddRange(files));
            int start = await Task.Run(() => ChooseStartIndex(files));
            if (request == _request) PlayQueue(files, start);
        }
        catch (OperationCanceledException)
        {
            Notify("Folder scan cancelled.");
        }
        catch (Exception ex)
        {
            Log.Error("Folder scan failed", ex);
            Notify("That folder couldn't be read.");
        }
        finally
        {
            IsScanning = false;
            _scanCts?.Dispose();
            _scanCts = null;
        }
    }

    /// <summary>Continue where the user left off: the most recently watched episode of this folder.</summary>
    private int ChooseStartIndex(List<string> files)
    {
        var recent = _library.GetRecent(300);
        foreach (var item in recent)
        {
            int idx = files.FindIndex(f => string.Equals(f, item.Path, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) continue;
            if (item.IsCompleted && idx + 1 < files.Count) return idx + 1;
            return idx;
        }
        return 0;
    }

    public void PlayItems(IReadOnlyList<MediaItem> context, MediaItem item)
    {
        var paths = context.Select(i => i.Path).ToList();
        int idx = paths.FindIndex(p => string.Equals(p, item.Path, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) { paths = new List<string> { item.Path }; idx = 0; }
        PlayQueue(paths, idx);
    }

    public async Task PlaySingleWithSiblingsAsync(MediaItem item)
    {
        if (!File.Exists(item.Path))
        {
            Notify("This video can't be found. It may have been moved or deleted.");
            return;
        }
        await OpenPathsAsync(new[] { item.Path });
    }

    public void PlayQueue(IReadOnlyList<string> paths, int index, IReadOnlyList<string>? subs = null)
    {
        ++_request;
        // Only entry from outside playback maximizes. In-session opens, queue
        // advances and Settings returns leave the user's window geometry alone.
        if (_nav.Current != Screen.Player && index >= 0 && index < paths.Count &&
            !MediaFileTypes.IsAudio(paths[index]) && System.Windows.Application.Current?.MainWindow is MainWindow window &&
            !window.IsFullscreen)
            window.WindowState = System.Windows.WindowState.Maximized;
        _player.OpenQueueAndStart(paths, index, subs);
        _nav.GoTo(Screen.Player);
    }

    private void Notify(string message)
    {
        if (_nav.Current == Screen.Player) _player.Toast(message);
        else _dialogs.ShowToast(message);
    }
}

/// <summary>Routes key presses to the right place using the user's shortcut map.</summary>
public sealed class ShortcutRouter
{
    private readonly SettingsService _settings;
    private readonly Navigator _nav;
    private readonly PlayerViewModel _player;
    private readonly MediaOpener _opener;

    public ShortcutRouter(SettingsService settings, Navigator nav, PlayerViewModel player, MediaOpener opener)
    {
        _settings = settings;
        _nav = nav;
        _player = player;
        _opener = opener;
    }

    /// <summary>Returns true when the key press was used.</summary>
    public bool HandleKey(KeyEventArgs e, bool captureActive)
    {
        if (captureActive) return false; // the Settings screen is recording a new shortcut

        var g = KeyNames.FromEvent(e);
        if (g == null) return false;

        // Plain keys must not steal typing from text boxes.
        if (e.OriginalSource is System.Windows.Controls.TextBox && !g.Value.Ctrl && !g.Value.Alt) return false;

        if (!_settings.Shortcuts.TryGetAction(g.Value, out var action)) return false;
        return Execute(action);
    }

    public bool Execute(ShortcutAction action)
    {
        switch (action)
        {
            case ShortcutAction.OpenVideo:
                _ = _opener.PromptOpenFilesAsync();
                return true;
            case ShortcutAction.OpenFolder:
                _ = _opener.PromptOpenFolderAsync();
                return true;
            case ShortcutAction.OpenSettings:
                if (_nav.Current == Screen.Settings)
                    _nav.GoTo(_nav.Previous == Screen.Player && _player.HasMedia ? Screen.Player : Screen.Home);
                else
                    _nav.GoTo(Screen.Settings);
                return true;
        }
        return _nav.Current == Screen.Player && _player.Execute(action);
    }
}
