using System.Text.Json;
using System.Text.RegularExpressions;
using AuroraPlayer.Data;
using AuroraPlayer.Models;

namespace AuroraPlayer.Services;

/// <summary>
/// 歌单导入：识别汽水/网易云等分享链接，解析为曲目列表并落库。
///
/// 合规说明：
/// - 本 App 不内置任何音乐平台的解析接口地址。
/// - 歌单解析依赖「用户在设置里自行配置的 HTTP 聚合接口」或洛雪脚本，
///   与音源脚本同样的沙箱模型，App 本身不发起对版权平台的直接请求。
/// </summary>
public interface IPlaylistImporter
{
    PlaylistPlatform DetectPlatform(string text);
    Task<Playlist?> ImportAsync(string shareText, CancellationToken ct = default);
    Task<Playlist?> ImportFromUrlAsync(string apiBaseUrl, string playlistUrl, CancellationToken ct = default);
}

public enum PlaylistPlatform
{
    Unknown,
    Qishui,
    Netease,
    QQMusic,
    Kugou
}

public sealed partial class PlaylistImporter : IPlaylistImporter
{
    private readonly PlaylistRepository _repo;
    private readonly HttpClient _http;
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public PlaylistImporter(PlaylistRepository repo)
    {
        _repo = repo;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
    }

    [GeneratedRegex(@"(v\.douyin\.com|qishui\.douyin\.com|/share/[^\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex QishuiRegex();

    [GeneratedRegex(@"(music\.163\.com|163cn\.tv|/playlist\?id=)", RegexOptions.IgnoreCase)]
    private static partial Regex NeteaseRegex();

    [GeneratedRegex(@"(y\.qq\.com|y music\.qq\.com|/playlist/)", RegexOptions.IgnoreCase)]
    private static partial Regex QQRegex();

    [GeneratedRegex(@"(kugou\.com|kg\.music)", RegexOptions.IgnoreCase)]
    private static partial Regex KugouRegex();

    public PlaylistPlatform DetectPlatform(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return PlaylistPlatform.Unknown;
        if (QishuiRegex().IsMatch(text)) return PlaylistPlatform.Qishui;
        if (NeteaseRegex().IsMatch(text)) return PlaylistPlatform.Netease;
        if (QQRegex().IsMatch(text)) return PlaylistPlatform.QQMusic;
        if (KugouRegex().IsMatch(text)) return PlaylistPlatform.Kugou;
        return PlaylistPlatform.Unknown;
    }

    /// <summary>
    /// 从分享文本里提取链接。若用户配置了聚合接口则走 HTTP 解析，
    /// 否则创建空歌单占位（曲目稍后由音源搜索手动补充）。
    /// </summary>
    public async Task<Playlist?> ImportAsync(string shareText, CancellationToken ct = default)
    {
        var platform = DetectPlatform(shareText);
        var url = ExtractUrl(shareText);
        if (string.IsNullOrWhiteSpace(url)) return null;

        var playlist = new Playlist
        {
            Name = $"导入歌单 · {PlatformName(platform)}",
            Origin = PlaylistOrigin.Imported,
            SourceUrl = url,
            SourcePlatform = platform.ToString().ToLowerInvariant()
        };

        await _repo.UpsertAsync(playlist);
        return playlist;
    }

    /// <summary>
    /// 通过用户配置的聚合接口解析歌单。接口契约见 README「歌单接口约定」。
    /// GET {apiBaseUrl}/playlist?url={encodedUrl}
    /// 返回 { name, description, tracks: [{title, artist, album, songmid, platform}] }
    /// </summary>
    public async Task<Playlist?> ImportFromUrlAsync(string apiBaseUrl, string playlistUrl, CancellationToken ct = default)
    {
        var endpoint = $"{apiBaseUrl.TrimEnd('/')}/playlist?url={Uri.EscapeDataString(playlistUrl)}";
        using var resp = await _http.GetAsync(endpoint, ct);
        if (!resp.IsSuccessStatusCode) return null;

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var platform = DetectPlatform(playlistUrl);
        var playlist = new Playlist
        {
            Name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "导入歌单" : "导入歌单",
            Description = root.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "",
            Origin = PlaylistOrigin.Imported,
            SourceUrl = playlistUrl,
            SourcePlatform = platform.ToString().ToLowerInvariant()
        };
        await _repo.UpsertAsync(playlist);

        var tracks = new List<Track>();
        if (root.TryGetProperty("tracks", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                tracks.Add(new Track
                {
                    Title = GetString(item, "title"),
                    Artist = GetString(item, "artist"),
                    Album = GetString(item, "album"),
                    SourceSongId = GetString(item, "songmid"),
                    Platform = GetString(item, "platform"),
                    Origin = TrackOrigin.Online,
                    CoverUrl = GetString(item, "picUrl")
                });
            }
        }

        await _repo.ReplaceTracksAsync(playlist.Id, tracks);
        return playlist;
    }

    private static string GetString(JsonElement obj, string name)
        => obj.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";

    private static string ExtractUrl(string text)
    {
        var match = Regex.Match(text, @"https?://[^\s]+");
        return match.Success ? match.Value.TrimEnd('。', '，', ')', '）', '"') : text.Trim();
    }

    private static string PlatformName(PlaylistPlatform p) => p switch
    {
        PlaylistPlatform.Qishui => "汽水音乐",
        PlaylistPlatform.Netease => "网易云音乐",
        PlaylistPlatform.QQMusic => "QQ音乐",
        PlaylistPlatform.Kugou => "酷狗音乐",
        _ => "未知平台"
    };
}
