using AuroraPlayer.Models;

namespace AuroraPlayer.Data;

/// <summary>曲目仓储：本地曲库的增删改查。</summary>
public sealed class TrackRepository
{
    private readonly AppDatabase _db;

    public TrackRepository(AppDatabase db) => _db = db;

    public Task<List<Track>> GetAllAsync()
        => _db.ReadAsync(() => _db.Connection.Table<Track>().OrderBy(t => t.Title).ToList());

    public Task<Track?> GetByIdAsync(string id)
        => _db.ReadAsync(() => _db.Connection.Table<Track>().FirstOrDefault(t => t.Id == id));

    public Task<List<Track>> SearchAsync(string keyword)
        => _db.ReadAsync(() =>
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return _db.Connection.Table<Track>().OrderBy(t => t.Title).ToList();

            var kw = $"%{keyword.Trim()}%";
            return _db.Connection.Query<Track>(
                "SELECT * FROM tracks WHERE Title LIKE ? OR Artist LIKE ? OR Album LIKE ? ORDER BY Title",
                kw, kw, kw);
        });

    public async Task UpsertAsync(IEnumerable<Track> tracks)
    {
        var list = tracks.ToList();
        await _db.WriteAsync(() =>
        {
            foreach (var track in list)
            {
                // 本地曲目以路径为唯一键，重复扫描不产生重复行
                var existing = string.IsNullOrEmpty(track.LocalPath)
                    ? _db.Connection.Table<Track>().FirstOrDefault(t => t.Id == track.Id)
                    : _db.Connection.Table<Track>().FirstOrDefault(t => t.LocalPath == track.LocalPath);

                if (existing is null)
                    _db.Connection.Insert(track);
                else
                    _db.Connection.Update(track);
            }
            return 0;
        });
    }

    public Task DeleteAsync(string id)
        => _db.WriteAsync(() => _db.Connection.Delete<Track>(id));

    public Task IncrementPlayCountAsync(string id)
        => _db.WriteAsync(() =>
        {
            _db.Connection.Execute("UPDATE tracks SET PlayCount = PlayCount + 1 WHERE Id = ?", id);
            return 0;
        });

    public Task<List<Track>> GetRecentlyPlayedAsync(int take = 20)
        => _db.ReadAsync(() =>
            _db.Connection.Query<Track>(
                "SELECT * FROM tracks WHERE PlayCount > 0 ORDER BY DateAdded DESC LIMIT ?", take));
}
