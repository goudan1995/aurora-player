using AuroraPlayer.Models;

namespace AuroraPlayer.Services;

/// <summary>播放状态。</summary>
public enum PlaybackState
{
    Stopped,
    Playing,
    Paused,
    Loading,
    Failed
}

/// <summary>
/// 播放服务抽象。UI 只依赖此接口，不直接碰 MediaElement。
/// 实现基于 CommunityToolkit MediaElement（iOS → AVPlayer），支持后台播放与锁屏控制。
/// </summary>
public interface IAudioPlayer : IDisposable
{
    IReadOnlyList<Track> Queue { get; }
    Track? Current { get; }
    PlaybackState State { get; }
    TimeSpan Position { get; }
    TimeSpan Duration { get; }
    double Volume { get; set; }

    event EventHandler<Track?>? CurrentChanged;
    event EventHandler<PlaybackState>? StateChanged;
    event EventHandler<(TimeSpan position, TimeSpan duration)>? ProgressChanged;

    Task SetQueueAsync(IEnumerable<Track> tracks, int startIndex = 0, CancellationToken ct = default);
    Task PlayAsync(CancellationToken ct = default);
    Task PauseAsync(CancellationToken ct = default);
    Task SeekAsync(TimeSpan position, CancellationToken ct = default);
    Task NextAsync(CancellationToken ct = default);
    Task PreviousAsync(CancellationToken ct = default);
    Task PlayTrackAsync(Track track, CancellationToken ct = default);
}
