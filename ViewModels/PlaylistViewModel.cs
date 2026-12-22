using System.Collections.ObjectModel;
using AuroraPlayer.Data;
using AuroraPlayer.Models;
using AuroraPlayer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuroraPlayer.ViewModels;

public partial class PlaylistViewModel : BaseViewModel
{
    private readonly PlaylistRepository _repo;
    private readonly IPlaylistImporter _importer;
    private readonly IAudioPlayer _player;

    [ObservableProperty]
    private ObservableCollection<Playlist> playlists = new();

    [ObservableProperty]
    private Playlist? selectedPlaylist;

    [ObservableProperty]
    private ObservableCollection<Track> tracks = new();

    [ObservableProperty]
    private string shareText = "";

    public PlaylistViewModel(PlaylistRepository repo, IPlaylistImporter importer, IAudioPlayer player)
    {
        _repo = repo;
        _importer = importer;
        _player = player;
    }

    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            Playlists = new ObservableCollection<Playlist>(await _repo.GetAllAsync());
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SelectPlaylist(Playlist playlist)
    {
        SelectedPlaylist = playlist;
        Tracks = new ObservableCollection<Track>(await _repo.GetTracksAsync(playlist.Id));
    }

    [RelayCommand]
    private async Task ImportShareLink()
    {
        if (string.IsNullOrWhiteSpace(ShareText)) return;
        IsBusy = true;
        StatusMessage = "正在识别歌单链接…";
        try
        {
            var platform = _importer.DetectPlatform(ShareText);
            var playlist = await _importer.ImportAsync(ShareText);
            StatusMessage = playlist is null
                ? "无法识别链接"
                : $"已创建歌单（{platform}）。在线曲目请在播放时由音源自动取址。";
            ShareText = "";
            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CreatePlaylist()
    {
        var playlist = new Playlist { Name = $"新建歌单 {DateTime.Now:MM-dd HH:mm}" };
        await _repo.UpsertAsync(playlist);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task PlayPlaylist()
    {
        if (SelectedPlaylist is null || Tracks.Count == 0) return;
        await _player.SetQueueAsync(Tracks);
        await _player.PlayAsync();
    }

    [RelayCommand]
    private async Task DeletePlaylist(Playlist playlist)
    {
        await _repo.DeleteAsync(playlist.Id);
        if (SelectedPlaylist?.Id == playlist.Id)
        {
            SelectedPlaylist = null;
            Tracks.Clear();
        }
        await LoadAsync();
    }
}
