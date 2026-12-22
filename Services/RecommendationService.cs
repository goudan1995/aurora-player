using AuroraPlayer.Data;
using AuroraPlayer.Models;

namespace AuroraPlayer.Services;

/// <summary>
/// 推荐服务：
/// - 基于本地听歌偏好（高频艺术家/专辑）生成「为你推荐」
/// - 提供「最近播放」「常听」等智能歌单
/// 不内置任何版权曲库，推荐对象全部来自用户自己的曲库或用户配置的在线源。
/// </summary>
public interface IRecommendationService
{
    Task<List<Track>> GetRecentlyPlayedAsync(int take = 30, CancellationToken ct = default);
    Task<List<Track>> GetMostPlayedAsync(int take = 30, CancellationToken ct = default);
    Task<List<Track>> GetForYouAsync(int take = 40, CancellationToken ct = default);
    Task<List<Playlist>> GetSmartPlaylistsAsync(CancellationToken ct = default);
}

public sealed class RecommendationService : IRecommendationService
{
    private readonly TrackRepository _tracks;
    private readonly PlaylistRepository _playlists;

    public RecommendationService(TrackRepository tracks, PlaylistRepository playlists)
    {
        _tracks = tracks;
        _playlists = playlists;
    }

    public Task<List<Track>> GetRecentlyPlayedAsync(int take, CancellationToken ct)
        => _tracks.GetRecentlyPlayedAsync(take);

    public async Task<List<Track>> GetMostPlayedAsync(int take, CancellationToken ct)
    {
        var all = await _tracks.GetAllAsync();
        return all.OrderByDescending(t => t.PlayCount)
            .Where(t => t.PlayCount > 0)
            .Take(take)
            .ToList();
    }

    /// <summary>
    /// 简易协同过滤：统计用户播放最多的艺术家，从曲库中挑同艺术家/同专辑的曲目，
    /// 按「该艺术家播放权重 × 曲目新鲜度」排序。全本地计算，不上传任何数据。
    /// </summary>
    public async Task<List<Track>> GetForYouAsync(int take, CancellationToken ct)
    {
        var all = await _tracks.GetAllAsync();
        if (all.Count == 0) return new List<Track>();

        var artistWeight = all
            .Where(t => t.PlayCount > 0)
            .GroupBy(t => t.Artist, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(t => t.PlayCount), StringComparer.OrdinalIgnoreCase);

        if (artistWeight.Count == 0)
            return all.OrderBy(_ => Guid.NewGuid()).Take(take).ToList();

        var maxWeight = artistWeight.Values.Max();
        return all
            .Select(t => new
            {
                Track = t,
                Score = (artistWeight.TryGetValue(t.Artist, out var w) ? (double)w / maxWeight : 0) * 100
                        + (t.PlayCount == 0 ? 20 : 0) // 给未听过的同艺术家曲目一点探索权重
            })
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Track.DateAdded)
            .Take(take)
            .Select(x => x.Track)
            .ToList();
    }

    public async Task<List<Playlist>> GetSmartPlaylistsAsync(CancellationToken ct)
    {
        var all = await _playlists.GetAllAsync();
        return all.Where(p => p.Origin == PlaylistOrigin.Recommended).ToList();
    }
}
