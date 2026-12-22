using SQLite;

namespace AuroraPlayer.Models;

/// <summary>
/// 洛雪音源脚本元数据。脚本正文以 UTF-8 文本保存在 AppData 目录，
/// 数据库只存元信息，避免把大段 JS 塞进 SQLite。
/// </summary>
[Table("source_scripts")]
public sealed record SourceScript
{
    [PrimaryKey]
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary>脚本里 @name 注释解析出的名称</summary>
    public string Name { get; init; } = "未命名音源";

    public string Description { get; init; } = "";

    public string Version { get; init; } = "1.0.0";

    public string Author { get; init; } = "";

    /// <summary>脚本文件在 AppData/SourceScripts 下的文件名</summary>
    public string FileName { get; init; } = "";

    /// <summary>导入来源：local-file / url</summary>
    public string ImportFrom { get; init; } = "";

    /// <summary>原始 URL（若从网络导入），便于更新</summary>
    public string SourceUrl { get; init; } = "";

    public bool IsEnabled { get; set; } = true;

    /// <summary>优先级，数字越小越优先；多渠道回落按此顺序</summary>
    public int Priority { get; set; }

    /// <summary>脚本声明支持的平台，逗号分隔，如 wy,tx,kg</summary>
    public string SupportedPlatforms { get; init; } = "";

    public DateTime DateImported { get; init; } = DateTime.UtcNow;

    /// <summary>最近一次初始化成功时间，用于诊断失效音源</summary>
    public DateTime? LastInitializedAt { get; set; }
}
