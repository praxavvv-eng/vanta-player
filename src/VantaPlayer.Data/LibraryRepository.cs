using System.Globalization;
using Microsoft.Data.Sqlite;
using VantaPlayer.Core.Services;
using VantaPlayer.Core.Models;

namespace VantaPlayer.Data;

/// <summary>One page of library results plus the total number of matching items (so the UI can offer "show more").</summary>
public sealed record LibraryPage(List<MediaItem> Items, int Total);

/// <summary>Media (video and audio) known to the app, their resume positions, favourites and history.</summary>
public sealed class LibraryRepository
{
    private const string Columns =
        "id, path, title, duration_ms, position_ms, last_played_utc, play_count, is_favorite, is_completed, added_utc, media_kind";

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
            "INSERT OR IGNORE INTO media_items(path, title, added_utc, media_kind) VALUES(@p, @t, @a, @k);",
            ("@p", path), ("@t", TitleFromPath(path)), ("@a", Now()), ("@k", (int)MediaFileTypes.KindOf(path)));
        return GetByPath(path)!;
    }

    /// <summary>Adds many videos at once (folder scan) without creating duplicates.</summary>
    public void AddRange(IEnumerable<string> paths)
    {
        _db.InTransaction(() =>
        {
            var now = Now();
            foreach (var p in paths)
                _db.Execute("INSERT OR IGNORE INTO media_items(path, title, added_utc, media_kind) VALUES(@p, @t, @a, @k);",
                    ("@p", p), ("@t", TitleFromPath(p)), ("@a", now), ("@k", (int)MediaFileTypes.KindOf(p)));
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

    public LibraryPage GetFavoritesPage(string? search, string sort, int offset, int limit)
        => Page("is_favorite = 1", search, sort, offset, limit);

    public LibraryPage GetLibraryPage(string? search, string sort, int offset, int limit)
        => Page("1 = 1", search, sort, offset, limit);

    /// <summary>Every favourite (no paging) - for small exports and tests.</summary>
    public List<MediaItem> GetAllFavorites() => GetFavoritesPage(null, "Name", 0, int.MaxValue).Items;

    private LibraryPage Page(string where, string? search, string sort, int offset, int limit)
    {
        // Natural order: "Episode 2" before "Episode 10". The id tie-breaker keeps pages stable.
        var order = sort == "Date"
            ? "COALESCE(last_played_utc, added_utc) DESC, id DESC"
            : "title COLLATE [NATURAL] ASC, id ASC";

        var filter = where;
        var args = new List<(string, object?)>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            filter += " AND (title LIKE @s ESCAPE '\\' OR path LIKE @s ESCAPE '\\')";
            args.Add(("@s", "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%"));
        }

        int total = (int)_db.Scalar<long>($"SELECT COUNT(*) FROM media_items WHERE {filter};", args.ToArray());

        var pageArgs = new List<(string, object?)>(args) { ("@l", Math.Max(0, limit)), ("@o", Math.Max(0, offset)) };
        var items = _db.Query($"SELECT {Columns} FROM media_items WHERE {filter} ORDER BY {order} LIMIT @l OFFSET @o;",
            Read, pageArgs.ToArray());
        return new LibraryPage(items, total);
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
        AddedUtc = ParseDate(r.GetString(9)),
        Kind = r.GetInt32(10) == 1 ? MediaKind.Audio : MediaKind.Video
    };

    private static DateTime ParseDate(string s)
        => DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.UtcNow;
}
