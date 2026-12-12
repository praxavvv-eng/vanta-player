using Microsoft.Data.Sqlite;
using VantaPlayer.Core.Diagnostics;

namespace VantaPlayer.Data;

/// <summary>
/// One shared SQLite connection guarded by a lock. Handles corruption by quarantining the bad file
/// and starting fresh, and falls back to an in-memory database if the disk cannot be used at all.
/// </summary>
public sealed class SqliteDatabase : IDisposable
{
    private const int SchemaVersion = 1;
    private readonly object _gate = new();
    private SqliteConnection _conn;
    private SqliteTransaction? _tx;

    /// <summary>False when the app had to fall back to an in-memory database (nothing will be saved).</summary>
    public bool IsPersistent { get; private set; }

    /// <summary>A non-technical note when something was repaired or could not be saved.</summary>
    public string? Warning { get; private set; }

    private SqliteDatabase(SqliteConnection conn, bool persistent, string? warning)
    {
        _conn = conn;
        IsPersistent = persistent;
        Warning = warning;
    }

    public static SqliteDatabase Open(string path)
    {
        string? warning = null;
        try
        {
            var conn = OpenAndCheck(path);
            return Initialize(new SqliteDatabase(conn, true, null));
        }
        catch (Exception ex)
        {
            Log.Error("Database open/check failed; attempting repair", ex);
            try
            {
                Quarantine(path);
                var conn = OpenAndCheck(path);
                warning = "Your library file was damaged, so VANTA started a fresh one. Your videos were not touched.";
                return Initialize(new SqliteDatabase(conn, true, warning));
            }
            catch (Exception ex2)
            {
                Log.Error("Database repair failed; using in-memory database", ex2);
                var mem = new SqliteConnection("Data Source=:memory:");
                mem.Open();
                warning = "VANTA couldn't save data on this computer, so history and settings won't be kept this time.";
                return Initialize(new SqliteDatabase(mem, false, warning));
            }
        }
    }

    private static SqliteConnection OpenAndCheck(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();

        var conn = new SqliteConnection(cs);
        conn.Open();
        try
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA quick_check;";
                var result = cmd.ExecuteScalar()?.ToString();
                if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Database integrity check failed: " + result);
            }
            return conn;
        }
        catch
        {
            conn.Dispose();
            throw;
        }
    }

    private static void Quarantine(string path)
    {
        SqliteConnection.ClearAllPools();
        var stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            var file = path + suffix;
            if (File.Exists(file))
            {
                try { File.Move(file, path + ".corrupt-" + stamp + suffix); }
                catch { try { File.Delete(file); } catch { } }
            }
        }
    }

    private static SqliteDatabase Initialize(SqliteDatabase db)
    {
        db.Execute("PRAGMA foreign_keys = ON;");
        try { db.Execute("PRAGMA journal_mode = WAL;"); } catch { /* in-memory databases ignore this */ }
        db.Execute("PRAGMA synchronous = NORMAL;");
        db.Migrate();
        return db;
    }

    private void Migrate()
    {
        long version = Scalar<long>("PRAGMA user_version;");
        if (version >= SchemaVersion) return;

        InTransaction(() =>
        {
            Execute(@"CREATE TABLE IF NOT EXISTS media_items(
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        path TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        title TEXT NOT NULL,
                        duration_ms INTEGER NOT NULL DEFAULT 0,
                        position_ms INTEGER NOT NULL DEFAULT 0,
                        last_played_utc TEXT NULL,
                        play_count INTEGER NOT NULL DEFAULT 0,
                        is_favorite INTEGER NOT NULL DEFAULT 0,
                        is_completed INTEGER NOT NULL DEFAULT 0,
                        added_utc TEXT NOT NULL);");
            Execute(@"CREATE TABLE IF NOT EXISTS play_history(
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        path TEXT NOT NULL,
                        played_utc TEXT NOT NULL,
                        position_ms INTEGER NOT NULL DEFAULT 0);");
            Execute(@"CREATE TABLE IF NOT EXISTS playlists(
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        name TEXT NOT NULL,
                        created_utc TEXT NOT NULL);");
            Execute(@"CREATE TABLE IF NOT EXISTS playlist_items(
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        playlist_id INTEGER NOT NULL REFERENCES playlists(id) ON DELETE CASCADE,
                        media_id INTEGER NOT NULL REFERENCES media_items(id) ON DELETE CASCADE,
                        sort_order INTEGER NOT NULL);");
            Execute(@"CREATE TABLE IF NOT EXISTS app_settings(
                        key TEXT PRIMARY KEY,
                        value TEXT NOT NULL);");
            Execute("CREATE INDEX IF NOT EXISTS ix_media_last_played ON media_items(last_played_utc);");
            Execute("CREATE INDEX IF NOT EXISTS ix_playlist_items_pl ON playlist_items(playlist_id, sort_order);");
            Execute($"PRAGMA user_version = {SchemaVersion};");
        });
    }

    public int Execute(string sql, params (string Name, object? Value)[] args)
    {
        lock (_gate)
        {
            using var cmd = CreateCommand(sql, args);
            return cmd.ExecuteNonQuery();
        }
    }

    public T? Scalar<T>(string sql, params (string Name, object? Value)[] args)
    {
        lock (_gate)
        {
            using var cmd = CreateCommand(sql, args);
            var value = cmd.ExecuteScalar();
            if (value == null || value is DBNull) return default;
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        }
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] args)
    {
        lock (_gate)
        {
            using var cmd = CreateCommand(sql, args);
            using var reader = cmd.ExecuteReader();
            var list = new List<T>();
            while (reader.Read()) list.Add(map(reader));
            return list;
        }
    }

    public long LastInsertId()
    {
        lock (_gate) return Scalar<long>("SELECT last_insert_rowid();");
    }

    /// <summary>Runs several statements atomically. Statements inside use the same locked connection.</summary>
    public void InTransaction(Action work)
    {
        lock (_gate)
        {
            if (_tx != null) { work(); return; } // already inside a transaction
            _tx = _conn.BeginTransaction();
            try
            {
                work();
                _tx.Commit();
            }
            catch
            {
                try { _tx.Rollback(); } catch { }
                throw;
            }
            finally
            {
                _tx.Dispose();
                _tx = null;
            }
        }
    }

    private SqliteCommand CreateCommand(string sql, (string Name, object? Value)[] args)
    {
        var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        if (_tx != null) cmd.Transaction = _tx;
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            try { _conn.Dispose(); } catch { }
        }
    }
}
