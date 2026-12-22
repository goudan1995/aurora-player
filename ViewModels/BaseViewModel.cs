using CommunityToolkit.Mvvm.ComponentModel;

namespace AuroraPlayer.ViewModels;

public abstract class BaseViewModel : ObservableObject
{
    private bool _isBusy;
    private string? _statusMessage;

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }
}
