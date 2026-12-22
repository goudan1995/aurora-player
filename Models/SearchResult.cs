namespace AuroraPlayer.Models;

/// <summary>音源搜索返回的规范化歌曲（未取址，仅元数据）</summary>
public sealed record SourceSong
{
    public string Id { get; init; } = "";

    public string Name { get; init; } = "";

    public string Singer { get; init; } = "";

    public string Album { get; init; } = "";

    public int Interval { get; init; }

    public string PicUrl { get; init; } = "";

    /// <summary>来源平台 wy/tx/kg/kw/mg</summary>
    public string Platform { get; init; } = "";

    /// <summary>来自哪个音源脚本</summary>
    public string SourceId { get; init; } = "";

    /// <summary>音源内部 songmid，取址时回传</summary>
    public string SongMid { get; init; } = "";
}

/// <summary>音源引擎的取址结果</summary>
public sealed record ResolvedUrl
{
    public string Url { get; init; } = "";

    public string Quality { get; init; } = "";

    public string Format { get; init; } = "";

    public int Bitrate { get; init; }

    public bool IsSuccess => !string.IsNullOrWhiteSpace(Url);
}

/// <summary>歌词结果（洛雪脚本返回多语歌词）</summary>
public sealed record LyricResult
{
    public string Lyric { get; init; } = "";
    public string? TranslateLyric { get; init; }
    public string? RomaLyric { get; init; }
}
