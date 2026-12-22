using AuroraPlayer.ViewModels;

namespace AuroraPlayer.Views;

public partial class DiscoverPage : ContentPage
{
    private readonly DiscoverViewModel _vm;

    public DiscoverPage(DiscoverViewModel vm)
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
