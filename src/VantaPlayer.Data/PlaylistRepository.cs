using System.Globalization;
using VantaPlayer.Core.Models;

namespace VantaPlayer.Data;

public sealed class PlaylistRepository
{
    private readonly SqliteDatabase _db;

    public PlaylistRepository(SqliteDatabase db) => _db = db;

    public List<PlaylistInfo> GetAll()
        => _db.Query(@"SELECT p.id, p.name, (SELECT COUNT(*) FROM playlist_items i WHERE i.playlist_id = p.id)
                       FROM playlists p ORDER BY p.name COLLATE NOCASE;",
            r => new PlaylistInfo { Id = r.GetInt64(0), Name = r.GetString(1), ItemCount = r.GetInt32(2) });

    public long Create(string name)
    {
        _db.Execute("INSERT INTO playlists(name, created_utc) VALUES(@n, @c);",
            ("@n", name.Trim()), ("@c", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
        return _db.LastInsertId();
    }

    public void Rename(long id, string name)
        => _db.Execute("UPDATE playlists SET name = @n WHERE id = @i;", ("@n", name.Trim()), ("@i", id));

    public void Delete(long id)
        => _db.Execute("DELETE FROM playlists WHERE id = @i;", ("@i", id));

    public List<MediaItem> GetItems(long playlistId)
        => _db.Query(@"SELECT m.id, m.path, m.title, m.duration_ms, m.position_ms, m.last_played_utc,
                              m.play_count, m.is_favorite, m.is_completed, m.added_utc, m.media_kind
                       FROM playlist_items i JOIN media_items m ON m.id = i.media_id
                       WHERE i.playlist_id = @p ORDER BY i.sort_order;",
            LibraryRepository.Read, ("@p", playlistId));

    public bool AddItem(long playlistId, long mediaId)
    {
        var exists = _db.Scalar<long>(
            "SELECT COUNT(*) FROM playlist_items WHERE playlist_id = @p AND media_id = @m;",
            ("@p", playlistId), ("@m", mediaId));
        if (exists > 0) return false;
        var next = _db.Scalar<long>("SELECT COALESCE(MAX(sort_order), 0) + 1 FROM playlist_items WHERE playlist_id = @p;",
            ("@p", playlistId));
        _db.Execute("INSERT INTO playlist_items(playlist_id, media_id, sort_order) VALUES(@p, @m, @o);",
            ("@p", playlistId), ("@m", mediaId), ("@o", next));
        return true;
    }

    public void RemoveItem(long playlistId, long mediaId)
        => _db.Execute("DELETE FROM playlist_items WHERE playlist_id = @p AND media_id = @m;",
            ("@p", playlistId), ("@m", mediaId));
}
