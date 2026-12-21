using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Models;
using VantaPlayer.Data;
using VantaPlayer.Desktop.Services;
using VantaPlayer.Playback;

namespace VantaPlayer.Desktop.ViewModels;

public sealed class HomeViewModel : ViewModelBase
{
    private readonly LibraryRepository _library;
    private readonly PlaylistRepository _playlists;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly Navigator _nav;
    private readonly SqliteDatabase _db;
    private readonly VlcEngine _engine;
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private string _segment = "Library";
    private string _searchText = "";
    private string _sortMode = "Name";
    private const int PageSize = 120;
    private int _libraryTotal;
    private PlaylistInfo? _selectedPlaylist;
    private bool _hasAnything;
    private int _refreshToken;

    public HomeViewModel(LibraryRepository library, PlaylistRepository playlists, SettingsService settings,
                         MediaOpener opener, DialogService dialogs, Navigator nav, SqliteDatabase db, VlcEngine engine)
    {
        _library = library;
        _playlists = playlists;
        _settings = settings;
        Opener = opener;
        _dialogs = dialogs;
        _nav = nav;
        _db = db;
        _engine = engine;
        _sortMode = settings.Current.LibrarySort == "Date" ? "Date" : "Name";

        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); _ = RefreshAsync(); };


        OpenVideoCommand = new AsyncRelayCommand(() => Opener.PromptOpenFilesAsync());
        OpenFolderCommand = new AsyncRelayCommand(() => Opener.PromptOpenFolderAsync());
        OpenSettingsCommand = new RelayCommand(() => _nav.GoTo(Screen.Settings));
        PlayItemCommand = new AsyncRelayCommand(PlayItemAsync);
        ToggleFavoriteCommand = new RelayCommand(p => { if (p is MediaItem m) ToggleFavorite(m); });
        RemoveItemCommand = new AsyncRelayCommand(RemoveItemAsync);
        ShowInExplorerCommand = new RelayCommand(p => { if (p is MediaItem m) ShowInExplorer(m); });
        NewPlaylistCommand = new AsyncRelayCommand(NewPlaylistAsync);
        RenamePlaylistCommand = new AsyncRelayCommand(RenamePlaylistAsync, () => SelectedPlaylist != null);
        DeletePlaylistCommand = new AsyncRelayCommand(DeletePlaylistAsync, () => SelectedPlaylist != null);
        PlayPlaylistCommand = new RelayCommand(PlayPlaylist, () => PlaylistItems.Count > 0);
        RemoveFromPlaylistCommand = new RelayCommand(p => { if (p is MediaItem m) RemoveFromPlaylist(m); });
        SelectPlaylistCommand = new RelayCommand(p => { if (p is PlaylistInfo pl) SelectedPlaylist = pl; });
        LoadMoreCommand = new AsyncRelayCommand(LoadMoreAsync, () => CanLoadMore);

    }

    public MediaOpener Opener { get; }

    public ObservableCollection<MediaItem> ContinueItems { get; } = new();
    public ObservableCollection<MediaItem> RecentItems { get; } = new();
    public ObservableCollection<MediaItem> LibraryItems { get; } = new();
    public ObservableCollection<PlaylistInfo> Playlists { get; } = new();
    public ObservableCollection<MediaItem> PlaylistItems { get; } = new();

    public ICommand OpenVideoCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand PlayItemCommand { get; }
    public ICommand ToggleFavoriteCommand { get; }
    public ICommand RemoveItemCommand { get; }
    public ICommand ShowInExplorerCommand { get; }
    public ICommand NewPlaylistCommand { get; }
    public ICommand RenamePlaylistCommand { get; }
    public ICommand DeletePlaylistCommand { get; }
    public ICommand PlayPlaylistCommand { get; }
    public ICommand RemoveFromPlaylistCommand { get; }
    public ICommand SelectPlaylistCommand { get; }
    public ICommand LoadMoreCommand { get; }

    /// <summary>How many items match the current search/segment (may be more than are shown so far).</summary>
    public int LibraryTotal { get => _libraryTotal; private set { if (Set(ref _libraryTotal, value)) { OnPropertyChanged(nameof(CanLoadMore)); OnPropertyChanged(nameof(LoadMoreText)); } } }
    public bool CanLoadMore => ShowLibraryList && LibraryItems.Count < LibraryTotal;
    public string LoadMoreText => $"Show more ({Math.Max(0, LibraryTotal - LibraryItems.Count)} remaining)";

    public string Greeting
    {
        get
        {
            int h = DateTime.Now.Hour;
            return h < 5 ? "Good night" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening";
        }
    }

    public string Segment
    {
        get => _segment;
        set { if (Set(ref _segment, value)) { OnPropertyChanged(nameof(ShowLibraryList)); OnPropertyChanged(nameof(ShowPlaylists)); _ = RefreshAsync(); } }
    }

    public bool ShowLibraryList => Segment != "Playlists";
    public bool ShowPlaylists => Segment == "Playlists";

    public string SearchText
    {
        get => _searchText;
        set { if (Set(ref _searchText, value)) { _searchTimer.Stop(); _searchTimer.Start(); } }
    }

    public string SortMode
    {
        get => _sortMode;
        set
        {
            if (!Set(ref _sortMode, value)) return;
            _settings.Current.LibrarySort = value;
            _settings.NotifyChanged();
            _ = RefreshAsync();
        }
    }

    public PlaylistInfo? SelectedPlaylist
    {
        get => _selectedPlaylist;
        set { if (Set(ref _selectedPlaylist, value)) { _ = LoadPlaylistItemsAsync(); } }
    }

    /// <summary>False when there is nothing at all to show (first launch): the empty state is displayed.</summary>
    public bool HasAnything { get => _hasAnything; private set { if (Set(ref _hasAnything, value)) OnPropertyChanged(nameof(IsEmptyState)); } }
    public bool IsEmptyState => !HasAnything;

    public string? Notice
    {
        get
        {
            if (!_engine.IsInitialized && _engine.InitError != null) return "The playback engine couldn't start: " + FriendlyHint();
            if (!_db.IsPersistent || _db.Warning != null) return _db.Warning;
            return null;
        }
    }

    private string FriendlyHint() => "please reinstall Aven Video Player (details are in the log folder).";

    // ============================================================ loading

    private MediaItem? _last;
    public MediaItem? Last => _last;
    public string LastAction => _last?.PositionMs >= 5000 && !_last.IsCompleted ? "Continue watching" : "Recently played";

    public async Task RefreshLastAsync()
    {
        int ticket = ++_lastRequest;
        try
        {
            var item = await Task.Run(() => _library.GetContinueWatching(1).FirstOrDefault() ?? _library.GetRecent(1).FirstOrDefault());
            if (ticket != _lastRequest) return;
            _last = item;
            if (item != null) _ = CheckMissingAsync(new List<MediaItem> {item});
            OnPropertyChanged(nameof(Last));
            OnPropertyChanged(nameof(LastAction));
        }
        catch (Exception ex) { Log.Warn("Loading recent playback failed", ex); }
    }
    private int _lastRequest;

    public async Task RefreshAsync()
    {
        int token = ++_refreshToken;
        string segment = Segment, search = SearchText, sort = SortMode;
        try
        {
            var data = await Task.Run(() =>
            {
                var cont = _library.GetContinueWatching(8);
                var recent = _library.GetRecent(12);
                var page = segment == "Favorites" ? _library.GetFavoritesPage(search, sort, 0, PageSize)
                         : segment == "Library" ? _library.GetLibraryPage(search, sort, 0, PageSize)
                         : new LibraryPage(new List<MediaItem>(), 0);
                var list = page.Items;
                int shownTotal = page.Total;
                var pls = _playlists.GetAll();
                int total = _library.Count();
                return (cont, recent, list, pls, total, shownTotal);
            });
            if (token != _refreshToken) return;

            Fill(ContinueItems, data.cont);
            var displayed = data.cont.Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Fill(RecentItems, data.recent.Where(i => displayed.Add(i.Path)).ToList());
            Fill(LibraryItems, data.list);
            LibraryTotal = data.shownTotal;
            OnPropertyChanged(nameof(CanLoadMore));
            OnPropertyChanged(nameof(LoadMoreText));

            long? selectedId = SelectedPlaylist?.Id;
            Playlists.Clear();
            foreach (var p in data.pls) Playlists.Add(p);
            _selectedPlaylist = Playlists.FirstOrDefault(p => p.Id == selectedId) ?? Playlists.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedPlaylist));
            if (segment == "Playlists") await LoadPlaylistItemsAsync();

            HasAnything = data.total > 0;
            OnPropertyChanged(nameof(Notice));
            OnPropertyChanged(nameof(Greeting));
            _ = CheckMissingAsync(ContinueItems.Concat(RecentItems).Concat(LibraryItems).ToList());
        }
        catch (Exception ex)
        {
            Log.Warn("Refreshing Home failed", ex);
        }
    }

    /// <summary>Appends the next page so very large libraries are fully reachable instead of silently cut off.</summary>
    private async Task LoadMoreAsync()
    {
        if (!CanLoadMore) return;
        int token = _refreshToken;
        string segment = Segment, search = SearchText, sort = SortMode;
        int offset = LibraryItems.Count;
        var page = await Task.Run(() => segment == "Favorites"
            ? _library.GetFavoritesPage(search, sort, offset, PageSize)
            : _library.GetLibraryPage(search, sort, offset, PageSize));
        if (token != _refreshToken || segment != Segment) return;   // the list was refreshed meanwhile
        foreach (var item in page.Items) LibraryItems.Add(item);
        LibraryTotal = page.Total;
        OnPropertyChanged(nameof(CanLoadMore));
        OnPropertyChanged(nameof(LoadMoreText));
        _ = CheckMissingAsync(page.Items);
    }

    private static void Fill(ObservableCollection<MediaItem> target, List<MediaItem> items)
    {
        target.Clear();
        foreach (var i in items) target.Add(i);
    }

    private static async Task CheckMissingAsync(List<MediaItem> items)
    {
        var missing = await Task.Run(() => items.Where(i => !File.Exists(i.Path)).ToList());
        foreach (var m in missing) m.IsMissing = true;
    }

    private async Task LoadPlaylistItemsAsync()
    {
        var pl = SelectedPlaylist;
        PlaylistItems.Clear();
        if (pl != null)
        {
            var items = await Task.Run(() => _playlists.GetItems(pl.Id));
            if (SelectedPlaylist?.Id == pl.Id) foreach (var i in items) PlaylistItems.Add(i);
        }
        OnPropertyChanged(nameof(PlaylistItems));
    }

    // ============================================================ item actions

    private async Task PlayItemAsync(object? p)
    {
        if (p is not MediaItem item) return;
        if (ShowLibraryList && LibraryItems.Contains(item) && File.Exists(item.Path))
            Opener.PlayItems(LibraryItems.ToList(), item);
        else if (ShowPlaylists && PlaylistItems.Contains(item) && File.Exists(item.Path))
            Opener.PlayItems(PlaylistItems.ToList(), item);
        else
            await Opener.PlaySingleWithSiblingsAsync(item);
    }

    private void ToggleFavorite(MediaItem item)
    {
        item.IsFavorite = !item.IsFavorite;
        bool fav = item.IsFavorite;
        var path = item.Path;
        _ = Task.Run(() => { try { _library.SetFavorite(path, fav); } catch (Exception ex) { Log.Warn("Favorite failed", ex); } });
        if (Segment == "Favorites" && !fav) LibraryItems.Remove(item);
    }

    private async Task RemoveItemAsync(object? p)
    {
        if (p is not MediaItem item) return;
        bool ok = await _dialogs.ConfirmAsync("Remove from Aven Video Player?",
            $"\"{item.Title}\" will be removed from your library and history. The video file itself is not deleted.", "Remove");
        if (!ok) return;
        var path = item.Path;
        await Task.Run(() => _library.Remove(path));
        await RefreshAsync();
    }

    private static void ShowInExplorer(MediaItem item)
    {
        try
        {
            if (File.Exists(item.Path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.Path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Warn("Show in Explorer failed", ex); }
    }

    // ============================================================ playlists

    public async Task AddToPlaylistAsync(long playlistId, MediaItem item)
    {
        bool added = await Task.Run(() =>
        {
            var m = _library.UpsertItem(item.Path);
            return _playlists.AddItem(playlistId, m.Id);
        });
        _dialogs.ShowToast(added ? "Added to playlist" : "Already in that playlist");
        await RefreshAsync();
    }

    public async Task CreatePlaylistAndAddAsync(MediaItem item)
    {
        var name = await _dialogs.PromptAsync("New playlist", "Give your playlist a name.", "", "Create");
        if (name == null) return;
        long id = await Task.Run(() => _playlists.Create(name));
        await AddToPlaylistAsync(id, item);
    }

    private async Task NewPlaylistAsync()
    {
        var name = await _dialogs.PromptAsync("New playlist", "Give your playlist a name.", "", "Create");
        if (name == null) return;
        long id = await Task.Run(() => _playlists.Create(name));
        await RefreshAsync();
        SelectedPlaylist = Playlists.FirstOrDefault(p => p.Id == id);
    }

    private async Task RenamePlaylistAsync()
    {
        var pl = SelectedPlaylist;
        if (pl == null) return;
        var name = await _dialogs.PromptAsync("Rename playlist", "Choose a new name.", pl.Name, "Rename");
        if (name == null) return;
        await Task.Run(() => _playlists.Rename(pl.Id, name));
        await RefreshAsync();
    }

    private async Task DeletePlaylistAsync()
    {
        var pl = SelectedPlaylist;
        if (pl == null) return;
        bool ok = await _dialogs.ConfirmAsync("Delete playlist?", $"\"{pl.Name}\" will be deleted. The videos in it are not affected.", "Delete");
        if (!ok) return;
        await Task.Run(() => _playlists.Delete(pl.Id));
        SelectedPlaylist = null;
        await RefreshAsync();
    }

    private void PlayPlaylist()
    {
        var items = PlaylistItems.Where(i => File.Exists(i.Path)).ToList();
        if (items.Count == 0) { _dialogs.ShowToast("None of the videos in this playlist can be found."); return; }
        Opener.PlayItems(items, items[0]);
    }

    private void RemoveFromPlaylist(MediaItem item)
    {
        var pl = SelectedPlaylist;
        if (pl == null) return;
        _ = Task.Run(() =>
        {
            try { _playlists.RemoveItem(pl.Id, item.Id); }
            catch (Exception ex) { Log.Warn("Removing from playlist failed", ex); }
        }).ContinueWith(_ => RunOnUi(() => { _ = RefreshAsync(); }));
    }
}
