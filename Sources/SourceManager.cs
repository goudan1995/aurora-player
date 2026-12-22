using AuroraPlayer.Data;
using AuroraPlayer.Models;

namespace AuroraPlayer.Sources;

/// <summary>音源编排层对外契约。</summary>
public interface ISourceManager
{
    Task InitializeAllAsync(CancellationToken ct = default);
    Task<SourceScript> ImportScriptAsync(string body, string fromUrl = "");
    Task<List<SourceScript>> GetScriptsAsync();
    Task SetEnabledAsync(string id, bool enabled);
    Task DeleteScriptAsync(string id);
    Task<SourceScript?> RefreshScriptAsync(string id);
    Task<List<SourceSong>> SearchAsync(string keyword, CancellationToken ct = default);
    Task<ResolvedUrl> ResolveUrlAsync(SourceSong song, string quality = "320k", CancellationToken ct = default);
    Task<Track> RefreshTrackUrlAsync(Track track, CancellationToken ct = default);
    Task<LyricResult?> GetLyricAsync(SourceSong song, CancellationToken ct = default);
    void ClearCache();
}

/// <summary>
/// 音源编排层：
/// - 管理已导入脚本的初始化与能力缓存
/// - 搜索聚合（多源并行）
/// - 取址多渠道回落（一个源失败自动切下一个）
/// - 直链短时缓存（避免重复解析）
/// 合规：App 不内置任何音源，脚本全部由用户自行导入。
/// </summary>
public sealed class SourceManager : ISourceManager
{
    private readonly SourceRepository _repo;
    private readonly ISourceEngine _engine;

    private readonly Dictionary<string, SourceCapabilities> _capabilities = new();
    private readonly Dictionary<string, ResolvedUrl> _urlCache = new();
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private bool _initialized;

    public SourceManager(SourceRepository repo, ISourceEngine engine)
    {
        _repo = repo;
        _engine = engine;
    }

    /// <summary>应用启动时调用：加载所有启用脚本的正文到缓存并初始化。</summary>
    public async Task InitializeAllAsync(CancellationToken ct = default)
    {
        await _initGate.WaitAsync(ct);
        try
        {
            if (_initialized) return;

            var scripts = await _repo.GetEnabledAsync();
            foreach (var script in scripts)
            {
                var body = await _repo.ReadScriptBodyAsync(script);
                if (body is null) continue;

                ScriptBodyCache.Set(script.Id, body);
                var caps = await _engine.InitializeAsync(script, body, ct);
                _capabilities[script.Id] = caps;

                script.IsEnabled = caps.IsInitialized;
                script.SupportedPlatforms = string.Join(",", caps.Platforms);
                script.LastInitializedAt = caps.IsInitialized ? DateTime.UtcNow : null;
                await _repo.UpsertAsync(script);
            }

            _initialized = true;
        }
        finally
        {
            _initGate.Release();
        }
    }

    /// <summary>导入脚本：支持从文本或 URL 导入，解析元数据后落库。</summary>
    public async Task<SourceScript> ImportScriptAsync(string body, string fromUrl = "")
    {
        var meta = _engine.ParseMetadata(body);
        var script = new SourceScript
        {
            Name = string.IsNullOrWhiteSpace(meta.Name) ? "未命名音源" : meta.Name,
            Description = meta.Description,
            Version = meta.Version,
            Author = meta.Author,
            ImportFrom = string.IsNullOrWhiteSpace(fromUrl) ? "local-file" : "url",
            SourceUrl = fromUrl,
            Priority = (await _repo.GetAllAsync()).Count
        };

        script.FileName = await _repo.SaveScriptBodyAsync(script.Id, body);
        var caps = await _engine.InitializeAsync(script, body);
        script.IsEnabled = caps.IsInitialized;
        script.SupportedPlatforms = string.Join(",", caps.Platforms);
        script.LastInitializedAt = caps.IsInitialized ? DateTime.UtcNow : null;

        await _repo.UpsertAsync(script);
        ScriptBodyCache.Set(script.Id, body);
        _capabilities[script.Id] = caps;
        return script;
    }

    public Task<List<SourceScript>> GetScriptsAsync() => _repo.GetAllAsync();

    public async Task SetEnabledAsync(string id, bool enabled)
    {
        var script = await _repo.GetByIdAsync(id);
        if (script is null) return;
        script.IsEnabled = enabled;
        await _repo.UpsertAsync(script);
        if (!enabled) _capabilities.Remove(id);
    }

    public async Task DeleteScriptAsync(string id)
    {
        var script = await _repo.GetByIdAsync(id);
        if (script is null) return;
        await _repo.DeleteAsync(script);
        ScriptBodyCache.Remove(id);
        _capabilities.Remove(id);
    }

    /// <summary>刷新脚本（重新从 URL 拉取正文）。</summary>
    public async Task<SourceScript?> RefreshScriptAsync(string id)
    {
        var script = await _repo.GetByIdAsync(id);
        if (script is null || string.IsNullOrWhiteSpace(script.SourceUrl)) return null;

        using var http = new HttpClient();
        var body = await http.GetStringAsync(script.SourceUrl);
        var meta = _engine.ParseMetadata(body);

        script.Name = meta.Name;
        script.Version = meta.Version;
        script.Description = meta.Description;
        script.FileName = await _repo.SaveScriptBodyAsync(script.Id, body);

        var caps = await _engine.InitializeAsync(script, body);
        script.IsEnabled = caps.IsInitialized;
        script.SupportedPlatforms = string.Join(",", caps.Platforms);
        script.LastInitializedAt = caps.IsInitialized ? DateTime.UtcNow : null;

        await _repo.UpsertAsync(script);
        ScriptBodyCache.Set(script.Id, body);
        _capabilities[id] = caps;
        return script;
    }

    /// <summary>
    /// 搜索：聚合搜索由「聚合搜索」音源提供（通常是 HTTP 接口），
    /// 洛雪脚本本身不含 search action。这里遍历所有声明支持该平台的脚本去搜索，
    /// 若脚本无搜索能力则由调用方（RecommendationService）用内置聚合接口兜底。
    /// </summary>
    public async Task<List<SourceSong>> SearchAsync(string keyword, CancellationToken ct = default)
    {
        // 预留：脚本源搜索能力有限，主要在 HTTP 聚合源完成。
        // 该方法供未来扩展脚本内 search action 使用，当前返回空由聚合服务兜底。
        await Task.CompletedTask;
        return new List<SourceSong>();
    }

    /// <summary>
    /// 取址：按脚本优先级逐个尝试，第一个拿到可用直链的胜出。
    /// 关键：在线曲目可能因平台不匹配失败，必须静默回落到下一个源。
    /// </summary>
    public async Task<ResolvedUrl> ResolveUrlAsync(SourceSong song, string quality = "320k", CancellationToken ct = default)
    {
        var cacheKey = $"{song.SongMid}|{song.Platform}|{quality}";
        if (_urlCache.TryGetValue(cacheKey, out var cached))
            return cached;

        var scripts = (await _repo.GetEnabledAsync())
            .Where(s => Supports(s, song.Platform))
            .OrderBy(s => s.Priority);

        foreach (var script in scripts)
        {
            try
            {
                var url = await _engine.GetMusicUrlAsync(script, song, quality, ct);
                if (url.IsSuccess)
                {
                    _urlCache[cacheKey] = url;
                    return url;
                }
            }
            catch (Exception)
            {
                // 单源失败静默回落，不中断整条链路
            }
        }

        return new ResolvedUrl();
    }

    /// <summary>给本地缓存的在线曲目刷新过期直链。</summary>
    public async Task<Track> RefreshTrackUrlAsync(Track track, CancellationToken ct = default)
    {
        if (track.Origin != TrackOrigin.Online) return track;
        if (track.HasPlayableUrl) return track;

        var song = new SourceSong
        {
            Id = track.SourceSongId,
            SongMid = track.SourceSongId,
            Name = track.Title,
            Singer = track.Artist,
            Album = track.Album,
            Platform = track.Platform,
            SourceId = track.SourceId,
            PicUrl = track.CoverUrl
        };

        var resolved = await ResolveUrlAsync(song, track.Quality, ct);
        return resolved.IsSuccess ? track with { AudioUrl = resolved.Url } : track;
    }

    /// <summary>取歌词：遍历支持该平台的脚本，取第一份非空歌词。</summary>
    public async Task<LyricResult?> GetLyricAsync(SourceSong song, CancellationToken ct = default)
    {
        var scripts = (await _repo.GetEnabledAsync())
            .Where(s => Supports(s, song.Platform))
            .OrderBy(s => s.Priority);

        foreach (var script in scripts)
        {
            try
            {
                var lyric = await _engine.GetLyricAsync(script, song, ct);
                if (lyric is not null && !string.IsNullOrWhiteSpace(lyric.Lyric))
                    return lyric;
            }
            catch (Exception)
            {
                // 回落
            }
        }
        return null;
    }

    private bool Supports(SourceScript script, string platform)
    {
        if (string.IsNullOrWhiteSpace(platform)) return true;
        if (!_capabilities.TryGetValue(script.Id, out var caps)) return true; // 未初始化时保守尝试

        if (caps.Platforms.Contains(platform)) return true;
        // 兜底：脚本声明了 local 也能处理 lyric/pic
        return caps.Platforms.Contains("local");
    }

    public void ClearCache()
    {
        _urlCache.Clear();
    }
}
