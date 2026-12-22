using System.Collections.ObjectModel;
using AuroraPlayer.Data;
using AuroraPlayer.Models;
using AuroraPlayer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuroraPlayer.ViewModels;

public partial class LibraryViewModel : BaseViewModel
{
    private readonly TrackRepository _repo;
    private readonly ILibraryScanner _scanner;
    private readonly IAudioPlayer _player;

    [ObservableProperty]
    private ObservableCollection<Track> tracks = new();

    [ObservableProperty]
    private string searchText = "";

    [ObservableProperty]
    private Track? selectedTrack;

    public LibraryViewModel(TrackRepository repo, ILibraryScanner scanner, IAudioPlayer player)
    {
        _repo = repo;
        _scanner = scanner;
        _player = player;
    }

    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var list = await _repo.GetAllAsync();
            Tracks = new ObservableCollection<Track>(list);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task Search()
    {
        var list = await _repo.SearchAsync(SearchText);
        Tracks = new ObservableCollection<Track>(list);
    }

    [RelayCommand]
    private async Task ImportFiles()
    {
        var files = await FilePicker.Default.PickMultipleAsync(new PickOptions
        {
            PickerTitle = "选择音频文件",
            FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
            {
                [DevicePlatform.iOS] = new[] { "public.audio", "public.mp3", "public.mpeg-4-audio", "org.xiph.flac" }
            })
        });
        if (files is null) return;

        IsBusy = true;
        try
        {
            var imported = await _scanner.ImportFilesAsync(files.Select(f => f.FullPath));
            await LoadAsync();
            StatusMessage = $"已导入 {imported.Count} 首";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PlayAll()
    {
        if (Tracks.Count == 0) return;
        await _player.SetQueueAsync(Tracks);
        await _player.PlayAsync();
    }

    [RelayCommand]
    private async Task PlayTrack(Track track)
    {
        await _player.PlayTrackAsync(track);
    }

    [RelayCommand]
    private async Task DeleteTrack(Track track)
    {
        await _repo.DeleteAsync(track.Id);
        await LoadAsync();
    }
}
