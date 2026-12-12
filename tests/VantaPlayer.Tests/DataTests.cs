using VantaPlayer.Core.Models;
using VantaPlayer.Data;
using Xunit;

namespace VantaPlayer.Tests;

public class DatabaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vanta-db-" + Guid.NewGuid().ToString("N"));
    private readonly string _dbPath;

    public DatabaseTests()
    {
        Directory.CreateDirectory(_dir);
        _dbPath = Path.Combine(_dir, "test.db");
    }

    public void Dispose()
    {
        try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void Creates_Database_And_Persists_Progress()
    {
        string path = Path.Combine(_dir, "Movie.mkv");
        using (var db = SqliteDatabase.Open(_dbPath))
        {
            Assert.True(db.IsPersistent);
            var lib = new LibraryRepository(db);
            lib.UpsertItem(path);
            lib.RecordPlayStart(path);
            lib.SaveProgress(path, 120000, 3600000, false);
        }
        using (var db = SqliteDatabase.Open(_dbPath))
        {
            var item = new LibraryRepository(db).GetByPath(path);
            Assert.NotNull(item);
            Assert.Equal(120000L, item!.PositionMs);
            Assert.Equal(1, item.PlayCount);
        }
    }

    [Fact]
    public void Duplicate_Paths_Are_Not_Duplicated()
    {
        using var db = SqliteDatabase.Open(_dbPath);
        var lib = new LibraryRepository(db);
        lib.UpsertItem(@"C:\Videos\A.mkv");
        lib.UpsertItem(@"c:\videos\a.mkv");
        lib.AddRange(new[] { @"C:\Videos\A.mkv", @"C:\Videos\B.mkv" });
        Assert.Equal(2, lib.Count());
    }

    [Fact]
    public void Continue_Watching_Excludes_Completed()
    {
        using var db = SqliteDatabase.Open(_dbPath);
        var lib = new LibraryRepository(db);
        lib.UpsertItem("a.mkv"); lib.RecordPlayStart("a.mkv"); lib.SaveProgress("a.mkv", 60000, 600000, false);
        lib.UpsertItem("b.mkv"); lib.RecordPlayStart("b.mkv"); lib.SaveProgress("b.mkv", 590000, 600000, true);
        var list = lib.GetContinueWatching(10);
        Assert.Single(list);
        Assert.Equal("a.mkv", list[0].Path);
    }

    [Fact]
    public void Clear_History_Keeps_Favorites_And_Items()
    {
        using var db = SqliteDatabase.Open(_dbPath);
        var lib = new LibraryRepository(db);
        lib.UpsertItem("a.mkv");
        lib.SetFavorite("a.mkv", true);
        lib.RecordPlayStart("a.mkv");
        lib.ClearHistory();
        Assert.Empty(lib.GetRecent(10));
        Assert.Single(lib.GetFavorites());
        Assert.Equal(1, lib.Count());
    }

    [Fact]
    public void Remove_Deletes_Only_The_Database_Row()
    {
        string file = Path.Combine(_dir, "Real.mkv");
        File.WriteAllText(file, "x");
        using var db = SqliteDatabase.Open(_dbPath);
        var lib = new LibraryRepository(db);
        lib.UpsertItem(file);
        lib.Remove(file);
        Assert.Equal(0, lib.Count());
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Settings_Roundtrip()
    {
        using var db = SqliteDatabase.Open(_dbPath);
        var repo = new SettingsRepository(db);
        var s = new AppSettings { HoldSpeed = 2.0, AccentColor = "#112233", Decoding = DecodingMode.Software };
        s.Shortcuts["Mute"] = "X";
        repo.Save(s);
        var loaded = repo.Load();
        Assert.Equal(2.0, loaded.HoldSpeed);
        Assert.Equal("#112233", loaded.AccentColor);
        Assert.Equal(DecodingMode.Software, loaded.Decoding);
        Assert.Equal("X", loaded.Shortcuts["Mute"]);
    }

    [Fact]
    public void Missing_Settings_Give_Defaults()
    {
        using var db = SqliteDatabase.Open(_dbPath);
        Assert.Equal(1.5, new SettingsRepository(db).Load().HoldSpeed);
    }

    [Fact]
    public void Corrupt_Database_Is_Replaced_Not_Fatal()
    {
        File.WriteAllText(_dbPath, "this is definitely not a sqlite database file, just garbage text " + new string('x', 400));
        using var db = SqliteDatabase.Open(_dbPath);
        Assert.NotNull(db.Warning);
        new LibraryRepository(db).UpsertItem("a.mkv");
        Assert.Equal(1, new LibraryRepository(db).Count());
    }

    [Fact]
    public void Playlists_Keep_Order_And_Reject_Duplicates()
    {
        using var db = SqliteDatabase.Open(_dbPath);
        var lib = new LibraryRepository(db);
        var pl = new PlaylistRepository(db);
        var a = lib.UpsertItem("a.mkv");
        var b = lib.UpsertItem("b.mkv");
        long id = pl.Create("Weekend");
        Assert.True(pl.AddItem(id, b.Id));
        Assert.True(pl.AddItem(id, a.Id));
        Assert.False(pl.AddItem(id, a.Id));
        var items = pl.GetItems(id);
        Assert.Equal("b.mkv", items[0].Path);
        Assert.Equal("a.mkv", items[1].Path);
        Assert.Equal(2, pl.GetAll()[0].ItemCount);
        pl.Delete(id);
        Assert.Empty(pl.GetAll());
        Assert.Equal(2, lib.Count());
    }
}
