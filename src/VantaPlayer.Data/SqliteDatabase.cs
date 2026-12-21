using Microsoft.Data.Sqlite;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Services;

namespace VantaPlayer.Data;

public sealed class DatabaseCorruptException : Exception
{
    public DatabaseCorruptException(string message) : base(message) { }
}

public sealed class DatabaseNewerVersionException : Exception
{
    public long Version { get; }
    public DatabaseNewerVersionException(long version) : base($"Database schema version {version} is newer than this program understands.") => Version = version;
}

public sealed class DatabaseMigrationException : Exception
{
    public DatabaseMigrationException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>
/// One shared SQLite connection guarded by a lock.
/// Safety rules: a database file is set aside ONLY when it is positively identified as corrupt (and nothing is ever
/// deleted); permission, locking, disk, newer-version and migration problems leave the file untouched and the app runs
/// from an in-memory database with a clear warning. Schema upgrades are transactional, versioned and backed up first.
/// </summary>
public sealed class SqliteDatabase : IDisposable
{
    /// <summary>Schema version this program writes. Version 1 = original schema, 2 = adds media_kind (audio support).</summary>
    public const int CurrentSchemaVersion = 2;

    private readonly object _gate = new();
    private readonly SqliteConnection _conn;
    private SqliteTransaction? _tx;

    /// <summary>False when running from memory: nothing will be saved.</summary>
    public bool IsPersistent { get; private set; }

    /// <summary>A plain-language note when something was repaired, upgraded or could not be saved.</summary>
    public string? Warning { get; private set; }

    public DatabaseFailure? Failure { get; private set; }
    public string? DatabasePath { get; private set; }
    public string? PreMigrationBackupPath { get; private set; }

    private SqliteDatabase(SqliteConnection conn, string? path, bool persistent)
    {
        _conn = conn;
        DatabasePath = path;
        IsPersistent = persistent;
    }

    /// <param name="busyTimeoutSeconds">How long to wait for a database that another program has locked.</param>
    /// <param name="quarantineStamp">Test hook: fixed suffix for set-aside files (default: the current time).</param>
    public static SqliteDatabase Open(string path, int busyTimeoutSeconds = 5, string? quarantineStamp = null)
    {
        try
        {
            return OpenPersistent(path, busyTimeoutSeconds);
        }
        catch (Exception ex)
        {
            var failure = Classify(ex);
            Log.Error("Opening the database failed (" + failure + ")", ex);

            if (DatabaseErrorClassifier.ShouldQuarantine(failure))
            {
                if (TryQuarantine(path, quarantineStamp ?? DateTime.Now.ToString("yyyyMMddHHmmss")))
                {
                    try
                    {
                        var fresh = OpenPersistent(path, busyTimeoutSeconds);
                        fresh.Failure = DatabaseFailure.Corruption;
                        fresh.Warning = DatabaseErrorClassifier.UserMessage(DatabaseFailure.Corruption);
                        return fresh;
                    }
                    catch (Exception ex2)
                    {
                        Log.Error("Creating a fresh database after quarantine failed", ex2);
                        return OpenInMemory(Classify(ex2), DatabaseErrorClassifier.UserMessage(Classify(ex2)));
                    }
                }
                return OpenInMemory(DatabaseFailure.Corruption,
                    "Aven Video Player found a damaged library file but couldn't set it aside, so it is running without saving. Nothing was deleted or changed.");
            }

            return OpenInMemory(failure, DatabaseErrorClassifier.UserMessage(failure));
        }
    }

    public static DatabaseFailure Classify(Exception ex) => ex switch
    {
        DatabaseCorruptException => DatabaseFailure.Corruption,
        DatabaseNewerVersionException => DatabaseFailure.NewerVersion,
        DatabaseMigrationException => DatabaseFailure.Other,
        SqliteException se => DatabaseErrorClassifier.FromSqliteCode(se.SqliteErrorCode),
        UnauthorizedAccessException => DatabaseFailure.Permission,
        IOException => DatabaseFailure.IoError,
        _ => DatabaseFailure.Other
    };

    private static SqliteDatabase OpenPersistent(string path, int busyTimeoutSeconds)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // SQLite can remove orphaned sidecars even when the main file is invalid.
        if (File.Exists(path))
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (input.Length >= 16)
            {
                Span<byte> header = stackalloc byte[16];
                input.ReadExactly(header);
                if (!header.SequenceEqual("SQLite format 3\0"u8))
                    throw new DatabaseCorruptException("Invalid SQLite file header");
            }
        }
        var conn = OpenAndCheck(path, busyTimeoutSeconds);
        try
        {
            var db = new SqliteDatabase(conn, path, true);
            db.Initialize();
            return db;
        }
        catch
        {
            conn.Dispose();   // release the file before anything else touches it
            throw;
        }
    }

    private static SqliteConnection OpenAndCheck(string path, int busyTimeoutSeconds)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            DefaultTimeout = Math.Max(1, busyTimeoutSeconds)
        }.ToString();

        var conn = new SqliteConnection(cs);
        try
        {
            conn.Open();
            RegisterCollation(conn);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA quick_check;";
            var result = cmd.ExecuteScalar()?.ToString();
            if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                throw new DatabaseCorruptException("Integrity check failed: " + result);
            return conn;
        }
        catch
        {
            conn.Dispose();
            throw;
        }
    }

    private static void RegisterCollation(SqliteConnection conn)
        => conn.CreateCollation("NATURAL", (x, y) => NaturalStringComparer.Instance.Compare(x, y));

    /// <summary>Moves the database and its -wal/-shm companions aside together. Never deletes; undoes partial moves.</summary>
    private static bool TryQuarantine(string path, string stamp)
    {
        SqliteConnection.ClearAllPools();
        var moved = new List<(string From, string To)>();
        try
        {
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var from = path + suffix;
                if (!File.Exists(from)) continue;
                var to = path + ".corrupt-" + stamp + suffix;
                File.Move(from, to);     // throws if the target exists: we never overwrite anything
                moved.Add((from, to));
            }
            Log.Warn("Set the damaged database aside as " + path + ".corrupt-" + stamp);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Could not set the damaged database aside; leaving it untouched", ex);
            for (int i = moved.Count - 1; i >= 0; i--)
            {
                try { File.Move(moved[i].To, moved[i].From); } catch (Exception undo) { Log.Error("Could not undo a partial move", undo); }
            }
            return false;
        }
    }

    private static SqliteDatabase OpenInMemory(DatabaseFailure failure, string message)
    {
        var mem = new SqliteConnection("Data Source=:memory:");
        mem.Open();
        RegisterCollation(mem);
        var db = new SqliteDatabase(mem, null, false) { Failure = failure, Warning = message };
        db.Initialize();
        return db;
    }

    // ------------------------------------------------------------------ schema

    private void Initialize()
    {
        // A library written by a newer Aven Video Player must not be touched at all (not even switched to WAL mode).
        long existing = Scalar<long>("PRAGMA user_version;");
        if (existing > CurrentSchemaVersion) throw new DatabaseNewerVersionException(existing);

        Execute("PRAGMA foreign_keys = ON;");
        if (IsPersistent)
        {
            try { Execute("PRAGMA journal_mode = WAL;"); } catch (SqliteException ex) { Log.Warn("WAL mode unavailable", ex); }
        }
        Execute("PRAGMA synchronous = NORMAL;");
        Migrate();
    }

    private void Migrate()
    {
        long version = Scalar<long>("PRAGMA user_version;");
        if (version > CurrentSchemaVersion) throw new DatabaseNewerVersionException(version);
        if (version == CurrentSchemaVersion) return;

        if (version >= 1 && IsPersistent && DatabasePath != null) BackupBeforeMigration(version);

        for (int v = (int)version + 1; v <= CurrentSchemaVersion; v++)
        {
            int target = v;
            try
            {
                InTransaction(() =>
                {
                    ApplyMigration(target);
                    Execute($"PRAGMA user_version = {target};");
                });
                Log.Info("Database upgraded to schema version " + target);
            }
            catch (Exception ex)
            {
                // The transaction was rolled back: the database is exactly as it was before this step.
                throw new DatabaseMigrationException($"Upgrading the library to version {target} failed.", ex);
            }
        }
    }

    private void ApplyMigration(int version)
    {
        switch (version)
        {
            case 1:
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
                break;

            case 2:
                // Additive: existing rows keep all their data; audio files already in the library get kind = 1.
                if (Scalar<long>("SELECT COUNT(*) FROM pragma_table_info('media_items') WHERE name = 'media_kind';") == 0)
                    Execute("ALTER TABLE media_items ADD COLUMN media_kind INTEGER NOT NULL DEFAULT 0;");
                Execute("UPDATE media_items SET media_kind = 1 WHERE " + MediaFileTypes.AudioPathSqlCondition("path") + ";");
                Execute("CREATE INDEX IF NOT EXISTS ix_media_kind ON media_items(media_kind);");
                break;

            default:
                throw new InvalidOperationException("Unknown schema version " + version);
        }
    }

    /// <summary>Copies the database before an upgrade so the previous version can always be restored by hand.</summary>
    private void BackupBeforeMigration(long fromVersion)
    {
        try
        {
            Execute("PRAGMA wal_checkpoint(TRUNCATE);");
            var path = DatabasePath!;
            var backup = $"{path}.backup-v{fromVersion}-{DateTime.Now:yyyyMMddHHmmss}";
            File.Copy(path, backup, overwrite: false);
            PreMigrationBackupPath = backup;
            Log.Info("Backed up the library before upgrading: " + backup);

            // Keep only the three newest backups.
            var dir = Path.GetDirectoryName(path)!;
            var old = Directory.EnumerateFiles(dir, Path.GetFileName(path) + ".backup-v*")
                               .OrderByDescending(File.GetCreationTimeUtc).Skip(3).ToList();
            foreach (var f in old) { try { File.Delete(f); } catch { /* harmless */ } }
        }
        catch (Exception ex)
        {
            // The upgrade itself is transactional and additive, so it can still proceed safely.
            Log.Warn("Could not create the pre-upgrade backup", ex);
        }
    }

    // ------------------------------------------------------------------ access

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
            if (_tx != null) { work(); return; }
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
