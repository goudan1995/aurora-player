using AuroraPlayer.Models;
using AuroraPlayer.Sources;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Primitives;
using CommunityToolkit.Maui.Views;

namespace AuroraPlayer.Services;

/// <summary>
/// 播放服务实现。
///
/// MediaElement 是 UI 控件，不能脱离视觉树工作。这里采用「服务持有队列与状态，
/// PlayerPage 在出现时把它的 MediaElement 通过 Attach 挂载进来」的模式：
/// - 服务负责队列、切歌、进度、直链刷新
/// - MediaElement 负责实际解码播放（iOS 底层是 AVPlayer）
/// 这样切到后台锁屏仍由 AVPlayer 会话维持播放。
/// </summary>
public sealed class AudioPlayerService : IAudioPlayer
{
    private readonly ISourceManager _sources;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private MediaElement? _media;
    private List<Track> _queue = new();
    private int _index = -1;
    private PlaybackState _state = PlaybackState.Stopped;
    private double _volume = 1.0;

    public AudioPlayerService(ISourceManager sources)
    {
        _sources = sources;
    }

    public IReadOnlyList<Track> Queue => _queue;
    public Track? Current => _index >= 0 && _index < _queue.Count ? _queue[_index] : null;
    public PlaybackState State => _state;
    public TimeSpan Position => _media?.Position ?? TimeSpan.Zero;
    public TimeSpan Duration => _media?.Duration ?? TimeSpan.Zero;

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            if (_media is not null) _media.Volume = _volume;
        }
    }

    public event EventHandler<Track?>? CurrentChanged;
    public event EventHandler<PlaybackState>? StateChanged;
    public event EventHandler<(TimeSpan, TimeSpan)>? ProgressChanged;

    /// <summary>由 PlayerPage 在加载时挂载 MediaElement，卸载时传入 null。</summary>
    public void Attach(MediaElement? media)
    {
        if (_media is not null)
        {
            _media.MediaEnded -= OnMediaEnded;
            _media.PositionChanged -= OnPositionChanged;
            _media.StateChanged -= OnMediaStateChanged;
        }

        _media = media;

        if (_media is not null)
        {
            _media.MediaEnded += OnMediaEnded;
            _media.PositionChanged += OnPositionChanged;
            _media.StateChanged += OnMediaStateChanged;
            _media.Volume = _volume;
        }
    }

    public async Task SetQueueAsync(IEnumerable<Track> tracks, int startIndex = 0, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _queue = tracks.ToList();
            _index = _queue.Count == 0 ? -1 : Math.Clamp(startIndex, 0, _queue.Count - 1);
            CurrentChanged?.Invoke(this, Current);
            if (_index >= 0) await LoadCurrentAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task PlayTrackAsync(Track track, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var existing = _queue.FindIndex(t => t.Id == track.Id);
            if (existing < 0)
            {
                _queue.Add(track);
                existing = _queue.Count - 1;
            }
            _index = existing;
            CurrentChanged?.Invoke(this, Current);
            await LoadCurrentAsync(ct);
            await PlayAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task PlayAsync(CancellationToken ct = default)
    {
        SetState(PlaybackState.Loading);
        if (_media is null) { SetState(PlaybackState.Failed); return; }

        // 在线曲目直链可能过期，播放前刷新
        var track = Current;
        if (track is not null && track.Origin == TrackOrigin.Online)
        {
            var refreshed = await _sources.RefreshTrackUrlAsync(track, ct);
            if (!ReferenceEquals(refreshed, track) && _index >= 0 && _index < _queue.Count)
            {
                _queue[_index] = refreshed;
                CurrentChanged?.Invoke(this, refreshed);
                _media.Source = MediaSource.FromUri(refreshed.AudioUrl);
            }
        }

        _media.Play();
    }

    public Task PauseAsync(CancellationToken ct = default)
    {
        _media?.Pause();
        return Task.CompletedTask;
    }

    public Task SeekAsync(TimeSpan position, CancellationToken ct = default)
    {
        if (_media is not null) _media.SeekTo(position);
        return Task.CompletedTask;
    }

    public async Task NextAsync(CancellationToken ct = default)
    {
        if (_queue.Count == 0) return;
        await _gate.WaitAsync(ct);
        try
        {
            _index = (_index + 1) % _queue.Count;
            CurrentChanged?.Invoke(this, Current);
            await LoadCurrentAsync(ct);
            _media?.Play();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task PreviousAsync(CancellationToken ct = default)
    {
        if (_queue.Count == 0) return;
        await _gate.WaitAsync(ct);
        try
        {
            _index = (_index - 1 + _queue.Count) % _queue.Count;
            CurrentChanged?.Invoke(this, Current);
            await LoadCurrentAsync(ct);
            _media?.Play();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task LoadCurrentAsync(CancellationToken ct)
    {
        var track = Current;
        if (_media is null || track is null) return;

        if (track.Origin == TrackOrigin.Local)
        {
            if (File.Exists(track.LocalPath))
                _media.Source = MediaSource.FromFile(track.LocalPath);
            else
                SetState(PlaybackState.Failed);
        }
        else
        {
            var resolved = await _sources.RefreshTrackUrlAsync(track, ct);
            if (resolved.HasPlayableUrl)
                _media.Source = MediaSource.FromUri(resolved.PlaybackUrl);
            else
                SetState(PlaybackState.Failed);
        }
    }

    private void OnMediaEnded(object? sender, EventArgs e)
    {
        _ = MainThread.InvokeOnMainThreadAsync(async () => await NextAsync());
    }

    private void OnPositionChanged(object? sender, MediaPositionChangedEventArgs e)
    {
        ProgressChanged?.Invoke(this, (e.Position, e.Duration));
    }

    private void OnMediaStateChanged(object? sender, MediaStateChangedEventArgs e)
    {
        var state = e.NewState switch
        {
            MediaElementState.Playing => PlaybackState.Playing,
            MediaElementState.Paused => PlaybackState.Paused,
            MediaElementState.Buffering => PlaybackState.Loading,
            MediaElementState.Opening => PlaybackState.Loading,
            MediaElementState.None => PlaybackState.Stopped,
            MediaElementState.Failed => PlaybackState.Failed,
            MediaElementState.Stopped => PlaybackState.Stopped,
            _ => _state
        };
        SetState(state);
    }

    private void SetState(PlaybackState state)
    {
        if (_state == state) return;
        _state = state;
        StateChanged?.Invoke(this, state);
    }

    public void Dispose()
    {
        Attach(null);
        _gate.Dispose();
    }
}
