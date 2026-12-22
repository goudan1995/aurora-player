using AuroraPlayer.Models;
using SQLite;

namespace AuroraPlayer.Data;

/// <summary>
/// SQLite 数据库门面。连接放在 AppDataDirectory，单例持有，
/// 所有仓储共享同一连接（SQLite 单连接线程安全由 sqlite-net 的锁保证）。
/// </summary>
public sealed class AppDatabase : IDisposable
{
    private readonly SQLiteConnection _db;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>供仓储使用的原始连接（读写串行化由本类的 WriteAsync 协调）。</summary>
    internal SQLiteConnection Connection => _db;

    public string ScriptsDirectory { get; }

    public AppDatabase()
    {
        var root = FileSystem.AppDataDirectory;
        var dbPath = Path.Combine(root, "aurora.db");
        _db = new SQLiteConnection(dbPath, flags: SQLiteOpenFlags.Create | SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.SharedCache);

        ScriptsDirectory = Path.Combine(root, "SourceScripts");
        if (!Directory.Exists(ScriptsDirectory))
            Directory.CreateDirectory(ScriptsDirectory);

        // 建表
        _db.CreateTable<Track>();
        _db.CreateTable<Playlist>();
        _db.CreateTable<PlaylistTrack>();
        _db.CreateTable<SourceScript>();

        // 建索引：曲库按标题/艺术家检索，歌单关联按歌单聚合
        _db.Execute("CREATE INDEX IF NOT EXISTS idx_tracks_title ON tracks(Title)");
        _db.Execute("CREATE INDEX IF NOT EXISTS idx_tracks_artist ON tracks(Artist)");
        _db.Execute("CREATE INDEX IF NOT EXISTS idx_pt_playlist ON playlist_tracks(PlaylistId)");
    }

    /// <summary>串行化写操作，避免多线程同时写 SQLite。</summary>
    internal async Task<T> WriteAsync<T>(Func<T> action)
    {
        await _gate.WaitAsync();
        try
        {
            return await Task.Run(action);
        }
        finally
        {
            _gate.Release();
        }
    }

    internal Task<T> ReadAsync<T>(Func<T> action) => Task.Run(action);

    public void Dispose()
    {
        _db.Dispose();
        _gate.Dispose();
    }
}
