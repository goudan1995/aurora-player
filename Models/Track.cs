using SQLite;

namespace AuroraPlayer.Models;

/// <summary>
/// 曲目来源：本地文件、音源脚本在线解析、聚合搜索结果。
/// </summary>
public enum TrackOrigin
{
    Local = 0,
    Online = 1
}

/// <summary>
/// 一首曲目。本地与在线共用同一模型，播放器无需区分来源。
/// 在线曲目的 AudioUrl 是临时直链，可能过期——过期时由 SourceManager 按 SourceId 重新取址。
/// </summary>
[Table("tracks")]
public sealed record Track
{
    [PrimaryKey]
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public string Title { get; init; } = "未知曲目";

    public string Artist { get; init; } = "未知艺术家";

    public string Album { get; init; } = "";

    /// <summary>时长（秒）</summary>
    public int Duration { get; init; }

    public string CoverUrl { get; init; } = "";

    /// <summary>本地封面文件绝对路径（优先于 CoverUrl）</summary>
    public string CoverPath { get; init; } = "";

    public TrackOrigin Origin { get; init; } = TrackOrigin.Local;

    /// <summary>本地音频文件绝对路径；在线曲目为空</summary>
    public string LocalPath { get; init; } = "";

    /// <summary>在线音频直链；本地曲目为空</summary>
    public string AudioUrl { get; init; } = "";

    /// <summary>在线音源内部分 ID（songmid / id），用于失效后重新取址</summary>
    public string SourceSongId { get; init; } = "";

    /// <summary>提供该曲目的音源脚本 ID；本地曲目为空</summary>
    public string SourceId { get; init; } = "";

    /// <summary>音源平台标识（wy/tx/kg/kw/mg），用于路由到正确的音源脚本</summary>
    public string Platform { get; init; } = "";

    public string Quality { get; init; } = "";

    public int PlayCount { get; set; }

    public DateTime DateAdded { get; init; } = DateTime.UtcNow;

    /// <summary>播放地址是否可直接用</summary>
    public bool HasPlayableUrl => Origin == TrackOrigin.Local
        ? File.Exists(LocalPath)
        : !string.IsNullOrWhiteSpace(AudioUrl);

    /// <summary>给播放器用的实际地址</summary>
    public string PlaybackUrl => Origin == TrackOrigin.Local ? LocalPath : AudioUrl;
}
