using SQLite;

namespace AuroraPlayer.Models;

/// <summary>歌单来源：自建 / 导入 / 推荐聚合</summary>
public enum PlaylistOrigin
{
    UserCreated = 0,
    Imported = 1,
    Recommended = 2
}

[Table("playlists")]
public sealed record Playlist
{
    [PrimaryKey]
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public string Name { get; init; } = "新建歌单";

    public string Description { get; init; } = "";

    public string CoverPath { get; init; } = "";

    public PlaylistOrigin Origin { get; init; } = PlaylistOrigin.UserCreated;

    /// <summary>导入歌单的原始链接（汽水/网易云等），便于刷新</summary>
    public string SourceUrl { get; init; } = "";

    /// <summary>来源平台标识，如 qishui / netease</summary>
    public string SourcePlatform { get; init; } = "";

    public DateTime DateCreated { get; init; } = DateTime.UtcNow;

    public DateTime DateModified { get; set; } = DateTime.UtcNow;
}

/// <summary>歌单与曲目的关联（多对多）</summary>
[Table("playlist_tracks")]
public sealed record PlaylistTrack
{
    [PrimaryKey]
    public string PlaylistId { get; init; } = "";

    [PrimaryKey]
    public string TrackId { get; init; } = "";

    public int SortOrder { get; init; }
}
