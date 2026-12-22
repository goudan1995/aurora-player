using System.Text.Json;
using System.Text.RegularExpressions;
using AuroraPlayer.Models;

namespace AuroraPlayer.Sources;

/// <summary>
/// 基于系统 JavaScriptCore 的洛雪音源引擎实现。
/// 每个脚本执行时创建独立沙箱，用完即弃，避免脚本间污染与内存泄漏。
/// </summary>
public sealed partial class JavaScriptCoreSourceEngine : ISourceEngine
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    [GeneratedRegex(@"@name\s+([^\r\n*]+)", RegexOptions.IgnoreCase)]
    private static partial Regex NameRegex();

    [GeneratedRegex(@"@description\s+([^\r\n*]+)", RegexOptions.IgnoreCase)]
    private static partial Regex DescRegex();

    [GeneratedRegex(@"@version\s+([^\r\n*\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"@author\s+([^\r\n*]+)", RegexOptions.IgnoreCase)]
    private static partial Regex AuthorRegex();

    [GeneratedRegex(@"@homepage\s+([^\r\n*\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex HomeRegex();

    public ScriptMetadata ParseMetadata(string scriptBody)
    {
        // JSDoc 头注释可能带 * 前缀，逐行 trim 掉
        string Clean(string? raw) => (raw ?? "").Trim().TrimStart('*').Trim();

        return new ScriptMetadata
        {
            Name = Clean(NameRegex().Match(scriptBody).Groups[1].Value),
            Description = Clean(DescRegex().Match(scriptBody).Groups[1].Value),
            Version = Clean(VersionRegex().Match(scriptBody).Groups[1].Value),
            Author = Clean(AuthorRegex().Match(scriptBody).Groups[1].Value),
            HomePage = Clean(HomeRegex().Match(scriptBody).Groups[1].Value)
        };
    }

    public async Task<SourceCapabilities> InitializeAsync(
        SourceScript script, string scriptBody, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await Task.Run(() =>
            {
                using var runtime = new LxJsRuntime();
                runtime.SetScriptInfo(ParseMetadata(scriptBody), scriptBody);
                runtime.ExecuteScript(scriptBody);

                var capabilities = ParseCapabilities(runtime.InitedPayloadJson);
                if (!capabilities.IsInitialized)
                {
                    return capabilities with
                    {
                        ErrorMessage = string.Join("; ", runtime.Logs.Take(3))
                    };
                }
                return capabilities;
            }, ct);
        }
        catch (Exception ex)
        {
            return new SourceCapabilities
            {
                IsInitialized = false,
                ErrorMessage = ex.Message
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ResolvedUrl> GetMusicUrlAsync(
        SourceScript script, SourceSong song, string quality, CancellationToken ct = default)
    {
        var payload = new
        {
            source = song.Platform,
            action = "musicUrl",
            info = new
            {
                type = NormalizeQuality(song.Platform, quality),
                musicInfo = BuildMusicInfo(song)
            }
        };

        var raw = await InvokeAsync(script, song, payload, ct);
        if (string.IsNullOrWhiteSpace(raw))
            return new ResolvedUrl();

        // 结果可能是纯字符串（url）或 {kind:'string'|'object', value:...}
        var value = ExtractValue(raw, out var isObject);
        if (isObject)
        {
            // 少数脚本返回 {url, quality, ...}
            using var doc = JsonDocument.Parse(value);
            if (doc.RootElement.TryGetProperty("url", out var urlEl))
                return new ResolvedUrl
                {
                    Url = urlEl.GetString() ?? "",
                    Quality = doc.RootElement.TryGetProperty("quality", out var q) ? q.GetString() ?? "" : quality,
                    Format = doc.RootElement.TryGetProperty("format", out var f) ? f.GetString() ?? "" : "",
                    Bitrate = doc.RootElement.TryGetProperty("bitrate", out var b) && b.TryGetInt32(out var bi) ? bi : 0
                };
        }

        return new ResolvedUrl { Url = value, Quality = quality };
    }

    public async Task<LyricResult?> GetLyricAsync(
        SourceScript script, SourceSong song, CancellationToken ct = default)
    {
        var payload = new
        {
            source = song.Platform,
            action = "lyric",
            info = new { musicInfo = BuildMusicInfo(song) }
        };

        var raw = await InvokeAsync(script, song, payload, ct);
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var value = ExtractValue(raw, out var isObject);
        if (!isObject) return new LyricResult { Lyric = value };

        try
        {
            using var doc = JsonDocument.Parse(value);
            var root = doc.RootElement;
            return new LyricResult
            {
                Lyric = root.TryGetProperty("lyric", out var l) ? l.GetString() ?? "" : "",
                TranslateLyric = root.TryGetProperty("tlyric", out var t) ? t.GetString() : null,
                RomaLyric = root.TryGetProperty("rlyric", out var r) ? r.GetString() : null
            };
        }
        catch (JsonException)
        {
            return new LyricResult { Lyric = value };
        }
    }

    public async Task<string?> GetPicAsync(
        SourceScript script, SourceSong song, CancellationToken ct = default)
    {
        var payload = new
        {
            source = song.Platform,
            action = "pic",
            info = new { musicInfo = BuildMusicInfo(song) }
        };

        var raw = await InvokeAsync(script, song, payload, ct);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var value = ExtractValue(raw, out var isObject);
        return isObject ? null : value;
    }

    /// <summary>加载脚本、调用 handler、取回结果的统一流程。</summary>
    private async Task<string?> InvokeAsync(
        SourceScript script, SourceSong song, object payload, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await Task.Run(() =>
            {
                var body = ScriptBodyCache.Get(script.Id);
                if (body is null) return null;

                using var runtime = new LxJsRuntime();
                runtime.SetScriptInfo(ParseMetadata(body), body);
                runtime.ExecuteScript(body);

                var payloadJson = JsonSerializer.Serialize(payload, _json);
                var result = runtime.CallHandler(payloadJson, out var error);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    var hint = string.Join("; ", runtime.Logs.Take(2));
                    throw new InvalidOperationException($"音源「{script.Name}」调用失败：{error} {hint}");
                }
                return result;
            }, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private SourceCapabilities ParseCapabilities(string? initedJson)
    {
        if (string.IsNullOrWhiteSpace(initedJson))
            return new SourceCapabilities { IsInitialized = false, ErrorMessage = "脚本未发送 inited 事件" };

        try
        {
            // initedJson 形如 {"inited":{...}}，也可能直接是 {...}
            using var doc = JsonDocument.Parse(initedJson);
            var root = doc.RootElement;
            var payload = root.TryGetProperty("inited", out var p) ? p : root;

            if (!payload.TryGetProperty("sources", out var sources))
                return new SourceCapabilities { IsInitialized = false, ErrorMessage = "inited 缺少 sources 字段" };

            var platforms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var qualitys = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var prop in sources.EnumerateObject())
            {
                platforms.Add(prop.Name);
                var list = new List<string>();
                if (prop.Value.TryGetProperty("qualitys", out var qs) && qs.ValueKind == JsonValueKind.Array)
                    list.AddRange(qs.EnumerateArray().Select(x => x.GetString() ?? ""));
                qualitys[prop.Name] = list;
            }

            return new SourceCapabilities
            {
                IsInitialized = true,
                Platforms = platforms,
                Qualitys = qualitys
            };
        }
        catch (JsonException ex)
        {
            return new SourceCapabilities { IsInitialized = false, ErrorMessage = ex.Message };
        }
    }

    private static object BuildMusicInfo(SourceSong song) => new
    {
        id = song.Id,
        songmid = song.SongMid,
        name = song.Name,
        singer = song.Singer,
        album = song.Album,
        interval = song.Interval,
        picUrl = song.PicUrl,
        songId = song.SongMid,
        vid = song.Id,
        copyrightId = 0,
        status = 0,
        types = new Dictionary<string, string>()
    };

    /// <summary>把标准音质名映射到脚本内部值（多数脚本用 128k/320k/flac 原样）。</summary>
    private static string NormalizeQuality(string platform, string quality)
        => quality switch
        {
            "standard" or "128k" => "128k",
            "exhigh" or "320k" => "320k",
            "lossless" or "flac" => "flac",
            "hires" or "flac24bit" => "flac24bit",
            _ => "128k"
        };

    /// <summary>解析 CallHandler 返回的包装对象，取出实际值。</summary>
    private static string ExtractValue(string raw, out bool isObject)
    {
        isObject = false;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.TryGetProperty("kind", out var kind) && root.TryGetProperty("value", out var value))
            {
                isObject = kind.GetString() == "object";
                return isObject ? value.GetRawText() : value.GetString() ?? "";
            }
        }
        catch (JsonException)
        {
            // 非 JSON，直接视作字符串 url
        }
        return raw;
    }

    public ValueTask DisposeAsync()
    {
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// 脚本正文缓存：避免每次播放都读磁盘。由 SourceManager 在脚本导入/更新时填充。
/// </summary>
internal static class ScriptBodyCache
{
    private static readonly Dictionary<string, string> Cache = new();
    private static readonly object Lock = new();

    internal static void Set(string id, string body)
    {
        lock (Lock) Cache[id] = body;
    }

    internal static string? Get(string id)
    {
        lock (Lock) return Cache.TryGetValue(id, out var v) ? v : null;
    }

    internal static void Remove(string id)
    {
        lock (Lock) Cache.Remove(id);
    }
}
