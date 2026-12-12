using System.Globalization;
using Microsoft.Data.Sqlite;
using VantaPlayer.Core.Models;

namespace VantaPlayer.Data;

/// <summary>Videos known to the app, their resume positions, favourites and history.</summary>
public sealed class LibraryRepository
{
    private const string Columns =
        "id, path, title, duration_ms, position_ms, last_played_utc, play_count, is_favorite, is_completed, added_utc";

    private readonly SqliteDatabase _db;

    public LibraryRepository(SqliteDatabase db) => _db = db;

    public static string TitleFromPath(string path)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        return string.IsNullOrWhiteSpace(name) ? path : name;
    }

    public MediaItem UpsertItem(string path)
    {
        _db.Execute(
            "INSERT OR IGNORE INTO media_items(path, title, added_utc) VALUES(@p, @t, @a);",
            ("@p", path), ("@t", TitleFromPath(path)), ("@a", Now()));
        return GetByPath(path)!;
    }

    /// <summary>Adds many videos at once (folder scan) without creating duplicates.</summary>
    public void AddRange(IEnumerable<string> paths)
    {
        _db.InTransaction(() =>
        {
            var now = Now();
            foreach (var p in paths)
                _db.Execute("INSERT OR IGNORE INTO media_items(path, title, added_utc) VALUES(@p, @t, @a);",
                    ("@p", p), ("@t", TitleFromPath(p)), ("@a", now));
        });
    }

    public MediaItem? GetByPath(string path)
        => _db.Query($"SELECT {Columns} FROM media_items WHERE path = @p LIMIT 1;", Read, ("@p", path)).FirstOrDefault();

    public MediaItem? GetById(long id)
        => _db.Query($"SELECT {Columns} FROM media_items WHERE id = @i LIMIT 1;", Read, ("@i", id)).FirstOrDefault();

    public void RecordPlayStart(string path)
    {
        var now = Now();
        _db.InTransaction(() =>
        {
            _db.Execute("UPDATE media_items SET last_played_utc = @n, play_count = play_count + 1 WHERE path = @p;",
                ("@n", now), ("@p", path));
            _db.Execute("INSERT INTO play_history(path, played_utc, position_ms) VALUES(@p, @n, 0);",
                ("@p", path), ("@n", now));
        });
    }

    public void SaveProgress(string path, long positionMs, long durationMs, bool completed)
    {
        _db.Execute(
            @"UPDATE media_items SET position_ms = @pos,
                     duration_ms = CASE WHEN @dur > 0 THEN @dur ELSE duration_ms END,
                     is_completed = @c
              WHERE path = @p;",
            ("@pos", completed ? 0L : positionMs), ("@dur", durationMs), ("@c", completed ? 1 : 0), ("@p", path));
    }

    public List<MediaItem> GetContinueWatching(int limit)
        => _db.Query($@"SELECT {Columns} FROM media_items
                        WHERE position_ms > 5000 AND is_completed = 0 AND last_played_utc IS NOT NULL
                        ORDER BY last_played_utc DESC LIMIT @l;", Read, ("@l", limit));

    public List<MediaItem> GetRecent(int limit)
        => _db.Query($@"SELECT {Columns} FROM media_items
                        WHERE last_played_utc IS NOT NULL
                        ORDER BY last_played_utc DESC LIMIT @l;", Read, ("@l", limit));

    public List<MediaItem> GetFavorites(string? search = null, string sort = "Name")
        => Query("is_favorite = 1", search, sort);

    public List<MediaItem> GetLibrary(string? search = null, string sort = "Name")
        => Query("1 = 1", search, sort);

    private List<MediaItem> Query(string where, string? search, string sort)
    {
        var order = sort switch
        {
            "Date" => "COALESCE(last_played_utc, added_utc) DESC",
            _ => "title COLLATE NOCASE ASC"
        };
        var sql = $"SELECT {Columns} FROM media_items WHERE {where}";
        var args = new List<(string, object?)>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            sql += " AND (title LIKE @s ESCAPE '\\' OR path LIKE @s ESCAPE '\\')";
            args.Add(("@s", "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%"));
        }
        sql += $" ORDER BY {order} LIMIT 500;";
        var list = _db.Query(sql, Read, args.ToArray());
        if (sort != "Date") return list.OrderBy(i => i.Title, VantaPlayer.Core.Services.NaturalStringComparer.Instance).ToList();
        return list;
    }

    public void SetFavorite(string path, bool favorite)
        => _db.Execute("UPDATE media_items SET is_favorite = @f WHERE path = @p;", ("@f", favorite ? 1 : 0), ("@p", path));

    /// <summary>Removes a video from the app (never touches the file on disk).</summary>
    public void Remove(string path)
        => _db.Execute("DELETE FROM media_items WHERE path = @p;", ("@p", path));

    /// <summary>Forgets what was watched and where. Favourites, playlists and the video files stay.</summary>
    public void ClearHistory()
    {
        _db.InTransaction(() =>
        {
            _db.Execute("DELETE FROM play_history;");
            _db.Execute("UPDATE media_items SET last_played_utc = NULL, position_ms = 0, play_count = 0, is_completed = 0;");
        });
    }

    public int Count() => (int)_db.Scalar<long>("SELECT COUNT(*) FROM media_items;");

    private static string Now() => DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

    internal static MediaItem Read(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        Path = r.GetString(1),
        Title = r.GetString(2),
        DurationMs = r.GetInt64(3),
        PositionMs = r.GetInt64(4),
        LastPlayedUtc = r.IsDBNull(5) ? null : ParseDate(r.GetString(5)),
        PlayCount = r.GetInt32(6),
        IsFavorite = r.GetInt32(7) != 0,
        IsCompleted = r.GetInt32(8) != 0,
        AddedUtc = ParseDate(r.GetString(9))
    };

    private static DateTime ParseDate(string s)
        => DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.UtcNow;
}
