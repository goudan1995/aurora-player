using AuroraPlayer.ViewModels;

namespace AuroraPlayer.Views;

public partial class PlaylistPage : ContentPage
{
    private readonly PlaylistViewModel _vm;

    public PlaylistPage(PlaylistViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadAsync();
    }
}
