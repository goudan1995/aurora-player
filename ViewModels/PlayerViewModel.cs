using AuroraPlayer.Models;
using AuroraPlayer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuroraPlayer.ViewModels;

public partial class PlayerViewModel : BaseViewModel
{
    private readonly IAudioPlayer _player;

    [ObservableProperty]
    private Track? currentTrack;

    [ObservableProperty]
    private PlaybackState playbackState = PlaybackState.Stopped;

    [ObservableProperty]
    private TimeSpan position;

    [ObservableProperty]
    private TimeSpan duration;

    [ObservableProperty]
    private double volume = 1.0;

    public PlayerViewModel(IAudioPlayer player)
    {
        _player = player;
        _player.CurrentChanged += (_, t) => CurrentTrack = t;
        _player.StateChanged += (_, s) =>
        {
            PlaybackState = s;
            OnPropertyChanged(nameof(PlaybackIcon));
        };
        _player.ProgressChanged += (_, p) =>
        {
            Position = p.position;
            Duration = p.duration;
        };

        CurrentTrack = _player.Current;
        PlaybackState = _player.State;
        Volume = _player.Volume;
    }

    // 修正属性名（去掉误输入的空格类名）
    public string PlaybackIcon => PlaybackState == PlaybackState.Playing ? "❚❚" : "▶";

    [RelayCommand]
    private async Task TogglePlay()
    {
        if (PlaybackState == PlaybackState.Playing)
            await _player.PauseAsync();
        else
            await _player.PlayAsync();
    }

    [RelayCommand]
    private async Task Next() => await _player.NextAsync();

    [RelayCommand]
    private async Task Previous() => await _player.PreviousAsync();

    [RelayCommand]
    private async Task Seek(TimeSpan value) => await _player.SeekAsync(value);

    partial void OnVolumeChanged(double value) => _player.Volume = value;
}
