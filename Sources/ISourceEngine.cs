using AuroraPlayer.Models;

namespace AuroraPlayer.Sources;

/// <summary>
/// 音源脚本引擎抽象。iOS 实现基于 JavaScriptCore。
/// 引擎只负责"加载一个脚本 + 执行协议调用"，多渠道调度由 SourceManager 负责。
/// </summary>
public interface ISourceEngine : IAsyncDisposable
{
    /// <summary>
    /// 加载并初始化脚本。解析头部元数据、注入 lx 环境、执行脚本、
    /// 捕获 inited 事件声明的能力。返回脚本声明支持的平台与音质。
    /// </summary>
    Task<SourceCapabilities> InitializeAsync(SourceScript script, string scriptBody, CancellationToken ct = default);

    /// <summary>调用脚本注册的 request handler 获取播放直链。</summary>
    Task<ResolvedUrl> GetMusicUrlAsync(
        SourceScript script,
        SourceSong song,
        string quality,
        CancellationToken ct = default);

    /// <summary>调用脚本的 lyric action（若该源支持）。</summary>
    Task<LyricResult?> GetLyricAsync(SourceScript script, SourceSong song, CancellationToken ct = default);

    /// <summary>调用脚本的 pic action（若该源支持）。</summary>
    Task<string?> GetPicAsync(SourceScript script, SourceSong song, CancellationToken ct = default);

    /// <summary>剥离脚本头部 JSDoc 元数据，不执行代码。</summary>
    ScriptMetadata ParseMetadata(string scriptBody);
}

/// <summary>脚本头部 @name/@version 等元数据。</summary>
public sealed record ScriptMetadata
{
    public string Name { get; init; } = "未命名音源";
    public string Description { get; init; } = "";
    public string Version { get; init; } = "1.0.0";
    public string Author { get; init; } = "";
    public string HomePage { get; init; } = "";
}

/// <summary>脚本 inited 事件声明的能力。</summary>
public sealed record SourceCapabilities
{
    public bool IsInitialized { get; init; }
    public HashSet<string> Platforms { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>平台 -> 支持的音质列表</summary>
    public Dictionary<string, List<string>> Qualitys { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public string? ErrorMessage { get; init; }
}
