using System.Collections.ObjectModel;
using AuroraPlayer.Models;
using AuroraPlayer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuroraPlayer.ViewModels;

/// <summary>发现页：基于本地听歌偏好的推荐，全部本地计算。</summary>
public partial class DiscoverViewModel : BaseViewModel
{
    private readonly IRecommendationService _recommendation;
    private readonly IAudioPlayer _player;

    [ObservableProperty]
    private ObservableCollection<Track> forYou = new();

    [ObservableProperty]
    private ObservableCollection<Track> recent = new();

    [ObservableProperty]
    private ObservableCollection<Track> mostPlayed = new();

    public DiscoverViewModel(IRecommendationService recommendation, IAudioPlayer player)
    {
        _recommendation = recommendation;
        _player = player;
    }

    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var forYou = await _recommendation.GetForYouAsync();
            var recent = await _recommendation.GetRecentlyPlayedAsync();
            var most = await _recommendation.GetMostPlayedAsync();
            ForYou = new ObservableCollection<Track>(forYou);
            Recent = new ObservableCollection<Track>(recent);
            MostPlayed = new ObservableCollection<Track>(most);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PlayForYou()
    {
        if (ForYou.Count == 0) return;
        await _player.SetQueueAsync(ForYou);
        await _player.PlayAsync();
    }

    [RelayCommand]
    private async Task PlayTrack(Track track) => await _player.PlayTrackAsync(track);
}
