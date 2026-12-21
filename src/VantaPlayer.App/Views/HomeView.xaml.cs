using System.Windows;
using System.Windows.Controls;
using VantaPlayer.Core.Models;
using VantaPlayer.Desktop.Controls;
using VantaPlayer.Desktop.ViewModels;

namespace VantaPlayer.Desktop.Views;

public partial class HomeView : UserControl
{
    private void SwitchLibrary(object sender, RoutedEventArgs e)
    {
        bool open = CollectionView.Visibility != Visibility.Visible;
        CollectionView.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Landing.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        if (open && DataContext is HomeViewModel vm) _ = vm.RefreshAsync();
        if (!open && DataContext is HomeViewModel home) _ = home.RefreshLastAsync();
        LibraryButton.Content = open ? "Back to Home" : "Library";
    }

    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Motion.EnterScreen(this);
            if (DataContext is HomeViewModel vm) _ = CollectionView.IsVisible ? vm.RefreshAsync() : vm.RefreshLastAsync();
        };
    }

    /// <summary>Builds the right-click menu for a media card (the playlist list is dynamic, so it is created on demand).</summary>
    private void Card_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement card || card.DataContext is not MediaItem item || DataContext is not HomeViewModel vm) return;

        var menu = new ContextMenu();
        menu.Items.Add(Item("Play", () => vm.PlayItemCommand.Execute(item)));
        menu.Items.Add(Item(item.IsFavorite ? "Remove from favourites" : "Add to favourites", () => vm.ToggleFavoriteCommand.Execute(item)));

        var addTo = new MenuItem { Header = "Add to playlist" };
        foreach (var pl in vm.Playlists)
        {
            var playlist = pl;
            addTo.Items.Add(Item(playlist.Name, () => _ = vm.AddToPlaylistAsync(playlist.Id, item)));
        }
        if (vm.Playlists.Count > 0) addTo.Items.Add(new Separator());
        addTo.Items.Add(Item("New playlist\u2026", () => _ = vm.CreatePlaylistAndAddAsync(item)));
        menu.Items.Add(addTo);

        if (vm.ShowPlaylists && vm.SelectedPlaylist != null && vm.PlaylistItems.Contains(item))
            menu.Items.Add(Item("Remove from this playlist", () => vm.RemoveFromPlaylistCommand.Execute(item)));

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Show in folder", () => vm.ShowInExplorerCommand.Execute(item)));
        menu.Items.Add(Item("Remove from Aven Video Player", () => vm.RemoveItemCommand.Execute(item)));
        card.ContextMenu = menu;
    }

    private static MenuItem Item(string header, Action action)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => action();
        return mi;
    }
}
