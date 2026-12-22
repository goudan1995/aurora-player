using AuroraPlayer.Models;

namespace AuroraPlayer.Data;

public sealed class PlaylistRepository
{
    private readonly AppDatabase _db;

    public PlaylistRepository(AppDatabase db) => _db = db;

    public Task<List<Playlist>> GetAllAsync()
        => _db.ReadAsync(() =>
            _db.Connection.Table<Playlist>().OrderBy(p => p.DateModified).ToList());

    public Task<Playlist?> GetByIdAsync(string id)
        => _db.ReadAsync(() => _db.Connection.Table<Playlist>().FirstOrDefault(p => p.Id == id));

    public Task UpsertAsync(Playlist playlist)
        => _db.WriteAsync(() =>
        {
            playlist.DateModified = DateTime.UtcNow;
            var existing = _db.Connection.Table<Playlist>().FirstOrDefault(p => p.Id == playlist.Id);
            if (existing is null) _db.Connection.Insert(playlist);
            else _db.Connection.Update(playlist);
            return 0;
        });

    public Task DeleteAsync(string id)
        => _db.WriteAsync(() =>
        {
            _db.Connection.Execute("DELETE FROM playlist_tracks WHERE PlaylistId = ?", id);
            _db.Connection.Delete<Playlist>(id);
            return 0;
        });

    /// <summary>读取歌单内曲目，按 SortOrder 排序，关联 tracks 表。</summary>
    public Task<List<Track>> GetTracksAsync(string playlistId)
        => _db.ReadAsync(() =>
            _db.Connection.Query<Track>(
                """
                SELECT t.* FROM tracks t
                INNER JOIN playlist_tracks pt ON pt.TrackId = t.Id
                WHERE pt.PlaylistId = ?
                ORDER BY pt.SortOrder
                """, playlistId));

    /// <summary>整体替换歌单曲目（导入歌单后调用）。</summary>
    public Task ReplaceTracksAsync(string playlistId, IReadOnlyList<Track> tracks)
        => _db.WriteAsync(() =>
        {
            _db.Connection.Execute("DELETE FROM playlist_tracks WHERE PlaylistId = ?", playlistId);
            for (var i = 0; i < tracks.Count; i++)
            {
                _db.Connection.InsertOrReplace(tracks[i]);
                _db.Connection.Insert(new PlaylistTrack
                {
                    PlaylistId = playlistId,
                    TrackId = tracks[i].Id,
                    SortOrder = i
                });
            }
            return 0;
        });

    public Task AddTrackAsync(string playlistId, string trackId)
        => _db.WriteAsync(() =>
        {
            var max = _db.Connection.ExecuteScalar<int>(
                "SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM playlist_tracks WHERE PlaylistId = ?", playlistId);
            _db.Connection.InsertOrReplace(new PlaylistTrack
            {
                PlaylistId = playlistId,
                TrackId = trackId,
                SortOrder = max
            });
            return 0;
        });
}
