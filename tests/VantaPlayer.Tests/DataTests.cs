using Microsoft.Data.Sqlite;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Services;
using VantaPlayer.Data;
using Xunit;

namespace VantaPlayer.Tests;

/// <summary>Shared helpers: temp folder per test and a database laid out exactly like the previous release (schema version 1).</summary>
public abstract class DatabaseTestBase : IDisposable
{
    protected readonly string Dir = Path.Combine(Path.GetTempPath(), "vanta-db-" + Guid.NewGuid().ToString("N"));
    protected readonly string DbPath;

    protected DatabaseTestBase()
    {
        Directory.CreateDirectory(Dir);
        DbPath = Path.Combine(Dir, "test.db");
    }

    public void Dispose()
    {
        try { SqliteConnection.ClearAllPools(); Directory.Delete(Dir, true); } catch { }
    }

    /// <summary>Creates a version-1 database (the schema shipped before audio support) with sample rows, using plain SQL.</summary>
    protected void CreateLegacyV1Database(params string[] paths)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DbPath, Pooling = false }.ToString());
        c.Open();
        void Exec(string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }
        Exec(@"CREATE TABLE media_items(id INTEGER PRIMARY KEY AUTOINCREMENT, path TEXT NOT NULL UNIQUE COLLATE NOCASE, title TEXT NOT NULL,
               duration_ms INTEGER NOT NULL DEFAULT 0, position_ms INTEGER NOT NULL DEFAULT 0, last_played_utc TEXT NULL,
               play_count INTEGER NOT NULL DEFAULT 0, is_favorite INTEGER NOT NULL DEFAULT 0, is_completed INTEGER NOT NULL DEFAULT 0, added_utc TEXT NOT NULL);");
        Exec("CREATE TABLE play_history(id INTEGER PRIMARY KEY AUTOINCREMENT, path TEXT NOT NULL, played_utc TEXT NOT NULL, position_ms INTEGER NOT NULL DEFAULT 0);");
        Exec("CREATE TABLE playlists(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, created_utc TEXT NOT NULL);");
        Exec(@"CREATE TABLE playlist_items(id INTEGER PRIMARY KEY AUTOINCREMENT, playlist_id INTEGER NOT NULL REFERENCES playlists(id) ON DELETE CASCADE,
               media_id INTEGER NOT NULL REFERENCES media_items(id) ON DELETE CASCADE, sort_order INTEGER NOT NULL);");
        Exec("CREATE TABLE app_settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);");
        int i = 0;
        foreach (var p in paths)
        {
            i++;
            Exec($"INSERT INTO media_items(path,title,duration_ms,position_ms,last_played_utc,play_count,is_favorite,added_utc) " +
                 $"VALUES('{p.Replace("'", "''")}','{Path.GetFileNameWithoutExtension(p)}',600000,{i * 1000 + 9000},'2026-01-01T00:00:00.0000000Z',{i},{(i == 1 ? 1 : 0)},'2026-01-01T00:00:00.0000000Z');");
        }
        Exec("INSERT INTO app_settings(key,value) VALUES('keep','me');");
        Exec("PRAGMA user_version = 1;");
    }

    protected static long UserVersion(string path)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt64(cmd.ExecuteScalar());
    }
}

public class DatabaseTests : DatabaseTestBase
{
    [Fact]
    public void Creates_Database_At_Current_Version_And_Persists_Progress()
    {
        string path = Path.Combine(Dir, "Movie.mkv");
        using (var db = SqliteDatabase.Open(DbPath))
        {
            Assert.True(db.IsPersistent);
            Assert.Null(db.Warning);
            var lib = new LibraryRepository(db);
            lib.UpsertItem(path);
            lib.RecordPlayStart(path);
            lib.SaveProgress(path, 120000, 3600000, false);
        }
        using (var db = SqliteDatabase.Open(DbPath))
        {
            var item = new LibraryRepository(db).GetByPath(path);
            Assert.NotNull(item);
            Assert.Equal(120000L, item!.PositionMs);
            Assert.Equal(1, item.PlayCount);
        }
        Assert.Equal((long)SqliteDatabase.CurrentSchemaVersion, UserVersion(DbPath));
    }

    [Fact]
    public void Duplicate_Paths_Are_Not_Duplicated()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.UpsertItem(@"C:\Videos\A.mkv");
        lib.UpsertItem(@"c:\videos\a.mkv");
        lib.AddRange(new[] { @"C:\Videos\A.mkv", @"C:\Videos\B.mkv" });
        Assert.Equal(2, lib.Count());
    }

    [Fact]
    public void Media_Kind_Is_Stored_From_The_Extension()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        Assert.Equal(MediaKind.Video, lib.UpsertItem(@"C:\m\a.mkv").Kind);
        Assert.Equal(MediaKind.Audio, lib.UpsertItem(@"C:\m\b.flac").Kind);
        lib.AddRange(new[] { @"C:\m\c.mp3", @"C:\m\d.mp4" });
        Assert.Equal(MediaKind.Audio, lib.GetByPath(@"C:\m\c.mp3")!.Kind);
        Assert.Equal(MediaKind.Video, lib.GetByPath(@"C:\m\d.mp4")!.Kind);
    }

    [Fact]
    public void Audio_Items_Appear_In_History_And_Resume()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.UpsertItem(@"C:\m\song.mp3");
        lib.RecordPlayStart(@"C:\m\song.mp3");
        lib.SaveProgress(@"C:\m\song.mp3", 90000, 240000, false);
        Assert.Single(lib.GetRecent(10));
        Assert.Single(lib.GetContinueWatching(10));
        Assert.True(lib.GetRecent(10)[0].IsAudio);
    }

    [Fact]
    public void Continue_Watching_Excludes_Completed()
    {
        using var db = SqliteDatabase.Open(DbPath);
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
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.UpsertItem("a.mkv");
        lib.SetFavorite("a.mkv", true);
        lib.RecordPlayStart("a.mkv");
        lib.ClearHistory();
        Assert.Empty(lib.GetRecent(10));
        Assert.Single(lib.GetAllFavorites());
        Assert.Equal(1, lib.Count());
    }

    [Fact]
    public void Remove_Deletes_Only_The_Database_Row()
    {
        string file = Path.Combine(Dir, "Real.mkv");
        File.WriteAllText(file, "x");
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.UpsertItem(file);
        lib.Remove(file);
        Assert.Equal(0, lib.Count());
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Settings_Roundtrip()
    {
        using var db = SqliteDatabase.Open(DbPath);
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
        using var db = SqliteDatabase.Open(DbPath);
        Assert.Equal(1.5, new SettingsRepository(db).Load().HoldSpeed);
    }

    [Fact]
    public void Playlists_Keep_Order_And_Reject_Duplicates()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        var pl = new PlaylistRepository(db);
        var a = lib.UpsertItem("a.mkv");
        var b = lib.UpsertItem("b.mp3");
        long id = pl.Create("Weekend");
        Assert.True(pl.AddItem(id, b.Id));
        Assert.True(pl.AddItem(id, a.Id));
        Assert.False(pl.AddItem(id, a.Id));
        var items = pl.GetItems(id);
        Assert.Equal("b.mp3", items[0].Path);
        Assert.True(items[0].IsAudio);
        Assert.Equal("a.mkv", items[1].Path);
        Assert.Equal(2, pl.GetAll()[0].ItemCount);
        pl.Delete(id);
        Assert.Empty(pl.GetAll());
        Assert.Equal(2, lib.Count());
    }
}

public class LibraryPagingTests : DatabaseTestBase
{
    [Fact]
    public void Large_Libraries_Are_Fully_Reachable_Page_By_Page()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.AddRange(Enumerable.Range(0, 1300).Select(i => $@"C:\m\Episode {i:0000}.mkv"));

        var seen = new List<string>();
        int offset = 0, total;
        do
        {
            var page = lib.GetLibraryPage(null, "Name", offset, 200);
            total = page.Total;
            seen.AddRange(page.Items.Select(x => x.Path));
            if (page.Items.Count == 0) break;
            offset += page.Items.Count;
        } while (offset < total);

        Assert.Equal(1300, total);
        Assert.Equal(1300, seen.Count);
        Assert.Equal(1300, seen.Distinct().Count());
    }

    [Fact]
    public void Natural_Sort_Holds_Across_Pages()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.AddRange(new[] { @"C:\m\Episode 10.mkv", @"C:\m\Episode 2.mkv", @"C:\m\Episode 1.mkv", @"C:\m\Episode 11.mkv" });
        var first = lib.GetLibraryPage(null, "Name", 0, 2).Items.Select(i => i.Title).ToList();
        var second = lib.GetLibraryPage(null, "Name", 2, 2).Items.Select(i => i.Title).ToList();
        Assert.Equal(new[] { "Episode 1", "Episode 2" }, first);
        Assert.Equal(new[] { "Episode 10", "Episode 11" }, second);
    }

    [Fact]
    public void Search_Counts_And_Pages_Only_Matches()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.AddRange(Enumerable.Range(0, 300).Select(i => $@"C:\m\Alpha {i}.mkv"));
        lib.AddRange(Enumerable.Range(0, 50).Select(i => $@"C:\m\Beta {i}.mp3"));
        var page = lib.GetLibraryPage("beta", "Name", 0, 20);
        Assert.Equal(50, page.Total);
        Assert.Equal(20, page.Items.Count);
        Assert.Equal(10, lib.GetLibraryPage("beta", "Name", 40, 20).Items.Count);
    }

    [Fact]
    public void Search_Treats_Wildcards_As_Plain_Text()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.AddRange(new[] { @"C:\m\100%.mkv", @"C:\m\a_b.mkv", @"C:\m\other.mkv" });
        Assert.Equal(1, lib.GetLibraryPage("100%", "Name", 0, 10).Total);
        Assert.Equal(1, lib.GetLibraryPage("a_b", "Name", 0, 10).Total);
    }

    [Fact]
    public void Favorites_Are_Paged_Separately()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.AddRange(Enumerable.Range(0, 30).Select(i => $@"C:\m\F{i:00}.mkv"));
        for (int i = 0; i < 25; i++) lib.SetFavorite($@"C:\m\F{i:00}.mkv", true);
        var page = lib.GetFavoritesPage(null, "Name", 20, 10);
        Assert.Equal(25, page.Total);
        Assert.Equal(5, page.Items.Count);
    }

    [Fact]
    public void Date_Sort_Puts_Recently_Played_First()
    {
        using var db = SqliteDatabase.Open(DbPath);
        var lib = new LibraryRepository(db);
        lib.AddRange(new[] { "a.mkv", "b.mkv" });
        lib.RecordPlayStart("b.mkv");
        Assert.Equal("b.mkv", lib.GetLibraryPage(null, "Date", 0, 10).Items[0].Path);
    }
}

public class DatabaseMigrationTests : DatabaseTestBase
{
    [Fact]
    public void Existing_Version1_Library_Is_Upgraded_Without_Losing_Data()
    {
        CreateLegacyV1Database(@"C:\m\movie.mkv", @"C:\m\song.MP3", @"C:\m\clip.mp4");

        using (var db = SqliteDatabase.Open(DbPath))
        {
            Assert.True(db.IsPersistent);
            Assert.Equal(3, new LibraryRepository(db).Count());

            var lib = new LibraryRepository(db);
            var movie = lib.GetByPath(@"C:\m\movie.mkv")!;
            Assert.Equal(MediaKind.Video, movie.Kind);
            Assert.True(movie.IsFavorite);                    // data preserved
            Assert.Equal(10000L, movie.PositionMs);
            Assert.Equal(MediaKind.Audio, lib.GetByPath(@"C:\m\song.MP3")!.Kind);   // classified during the upgrade
            Assert.Equal(MediaKind.Video, lib.GetByPath(@"C:\m\clip.mp4")!.Kind);
            Assert.Equal("me", db.Scalar<string>("SELECT value FROM app_settings WHERE key='keep';"));
            Assert.NotNull(db.PreMigrationBackupPath);
        }
        Assert.Equal((long)SqliteDatabase.CurrentSchemaVersion, UserVersion(DbPath));
        Assert.Single(Directory.GetFiles(Dir, "test.db.backup-v1-*"));
    }

    [Fact]
    public void Opening_An_Upgraded_Library_Again_Is_A_No_Op()
    {
        CreateLegacyV1Database(@"C:\m\movie.mkv");
        using (SqliteDatabase.Open(DbPath)) { }
        using var db = SqliteDatabase.Open(DbPath);
        Assert.True(db.IsPersistent);
        Assert.Null(db.PreMigrationBackupPath);
        Assert.Equal(1, new LibraryRepository(db).Count());
    }

    [Fact]
    public void A_Failing_Upgrade_Leaves_The_Original_Library_Untouched()
    {
        CreateLegacyV1Database(@"C:\m\song.mp3");
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DbPath, Pooling = false }.ToString()))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            // A trigger that makes the upgrade's UPDATE fail, simulating any migration error.
            cmd.CommandText = "CREATE TRIGGER block_update BEFORE UPDATE ON media_items BEGIN SELECT RAISE(ABORT, 'blocked'); END;";
            cmd.ExecuteNonQuery();
        }

        using (var db = SqliteDatabase.Open(DbPath))
        {
            Assert.False(db.IsPersistent);                 // runs from memory...
            Assert.NotNull(db.Warning);                    // ...and says so
            Assert.Contains("not changed", db.Warning!);
            Assert.NotEqual(DatabaseFailure.Corruption, db.Failure!.Value);
        }
        Assert.Empty(Directory.GetFiles(Dir, "*.corrupt-*"));   // never quarantined
        Assert.Equal(1L, UserVersion(DbPath));                  // still the old version, not half-upgraded

        using var verify = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DbPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        verify.Open();
        using var q = verify.CreateCommand();
        q.CommandText = "SELECT COUNT(*) FROM media_items WHERE path = 'C:\\m\\song.mp3';";
        Assert.Equal(1L, Convert.ToInt64(q.ExecuteScalar()));
        Assert.True(File.Exists(DbPath));
    }

    [Fact]
    public void A_Library_From_A_Newer_Version_Is_Never_Modified()
    {
        CreateLegacyV1Database(@"C:\m\movie.mkv");
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DbPath, Pooling = false }.ToString()))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA user_version = 99;";
            cmd.ExecuteNonQuery();
        }
        using (var db = SqliteDatabase.Open(DbPath))
        {
            Assert.False(db.IsPersistent);
            Assert.Equal(DatabaseFailure.NewerVersion, db.Failure);
            Assert.NotNull(db.Warning);
        }
        Assert.Equal(99L, UserVersion(DbPath));
        Assert.Empty(Directory.GetFiles(Dir, "*.corrupt-*"));
    }
}

public class DatabaseRecoveryTests : DatabaseTestBase
{
    private static byte[] Garbage() => System.Text.Encoding.ASCII.GetBytes("this is definitely not a sqlite database file " + new string('x', 600));

    [Fact]
    public void A_Genuinely_Corrupt_File_Is_Set_Aside_Not_Deleted_And_A_Fresh_Library_Is_Created()
    {
        File.WriteAllBytes(DbPath, Garbage());
        using var db = SqliteDatabase.Open(DbPath, quarantineStamp: "unit");

        Assert.True(db.IsPersistent);
        Assert.Equal(DatabaseFailure.Corruption, db.Failure);
        Assert.NotNull(db.Warning);
        Assert.Equal(Garbage(), File.ReadAllBytes(DbPath + ".corrupt-unit"));   // original bytes preserved
        new LibraryRepository(db).UpsertItem("a.mkv");
        Assert.Equal(1, new LibraryRepository(db).Count());
    }

    [Fact]
    public void Wal_And_Shm_Companions_Are_Set_Aside_Together()
    {
        File.WriteAllBytes(DbPath, Garbage());
        File.WriteAllText(DbPath + "-wal", "wal data");
        File.WriteAllText(DbPath + "-shm", "shm data");
        using var db = SqliteDatabase.Open(DbPath, quarantineStamp: "pair");
        Assert.True(File.Exists(DbPath + ".corrupt-pair"));
        Assert.Equal("wal data", File.ReadAllText(DbPath + ".corrupt-pair-wal"));
        Assert.Equal("shm data", File.ReadAllText(DbPath + ".corrupt-pair-shm"));
    }

    [Fact]
    public void If_Setting_The_File_Aside_Fails_Nothing_Is_Deleted()
    {
        File.WriteAllBytes(DbPath, Garbage());
        File.WriteAllText(DbPath + ".corrupt-blocked", "already here");       // makes the rename fail
        using var db = SqliteDatabase.Open(DbPath, quarantineStamp: "blocked");

        Assert.False(db.IsPersistent);
        Assert.Contains("Nothing was deleted", db.Warning!);
        Assert.Equal(Garbage(), File.ReadAllBytes(DbPath));                    // still there, untouched
        Assert.Equal("already here", File.ReadAllText(DbPath + ".corrupt-blocked"));
    }

    [Fact]
    public void A_Locked_Library_Is_Not_Mistaken_For_Corruption()
    {
        CreateLegacyV1Database(@"C:\m\movie.mkv");
        var original = File.ReadAllBytes(DbPath);

        using var blocker = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DbPath, Pooling = false }.ToString());
        blocker.Open();
        using (var cmd = blocker.CreateCommand())
        {
            cmd.CommandText = "PRAGMA locking_mode = EXCLUSIVE; BEGIN EXCLUSIVE;";
            cmd.ExecuteNonQuery();
        }

        using (var db = SqliteDatabase.Open(DbPath, busyTimeoutSeconds: 1))
        {
            Assert.False(db.IsPersistent);
            Assert.Equal(DatabaseFailure.Locked, db.Failure);
            Assert.Contains("without saving", db.Warning!);       // the user is told nothing will persist
        }

        Assert.Empty(Directory.GetFiles(Dir, "*.corrupt-*"));
        Assert.True(File.Exists(DbPath));
        blocker.Dispose();
        Assert.Equal(original, File.ReadAllBytes(DbPath));
    }

    [Fact]
    public void A_Valid_Library_Survives_A_Non_Corruption_Error_And_Opens_Again_Afterwards()
    {
        CreateLegacyV1Database(@"C:\m\a.mkv", @"C:\m\b.mp3");

        var blocker = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DbPath, Pooling = false }.ToString());
        blocker.Open();
        using (var cmd = blocker.CreateCommand())
        {
            cmd.CommandText = "PRAGMA locking_mode = EXCLUSIVE; BEGIN EXCLUSIVE;";
            cmd.ExecuteNonQuery();
        }
        using (SqliteDatabase.Open(DbPath, busyTimeoutSeconds: 1)) { }
        blocker.Dispose();
        SqliteConnection.ClearAllPools();

        using var db = SqliteDatabase.Open(DbPath);            // the lock is gone: normal start, all data present
        Assert.True(db.IsPersistent);
        Assert.Equal(2, new LibraryRepository(db).Count());
    }

    [Fact]
    public void In_Memory_Fallback_Is_Fully_Usable_And_Never_Persists()
    {
        File.WriteAllBytes(DbPath, Garbage());
        File.WriteAllText(DbPath + ".corrupt-x", "block");
        using var db = SqliteDatabase.Open(DbPath, quarantineStamp: "x");
        Assert.False(db.IsPersistent);
        var lib = new LibraryRepository(db);
        lib.UpsertItem("a.mkv");
        Assert.Equal(1, lib.Count());
        new SettingsRepository(db).Save(new AppSettings { HoldSpeed = 3.0 });
        Assert.Equal(3.0, new SettingsRepository(db).Load().HoldSpeed);
    }
}
