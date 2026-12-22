using AuroraPlayer.ViewModels;

namespace AuroraPlayer.Views;

public partial class SourcesPage : ContentPage
{
    private readonly SourcesViewModel _vm;

    public SourcesPage(SourcesViewModel vm)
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
