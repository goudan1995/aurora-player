using AuroraPlayer.Services;
using AuroraPlayer.ViewModels;
using CommunityToolkit.Maui.Views;

namespace AuroraPlayer.Views;

public partial class PlayerPage : ContentPage
{
    private readonly PlayerViewModel _vm;
    private readonly IAudioPlayer _player;

    public PlayerPage(PlayerViewModel vm, IAudioPlayer player)
    {
        InitializeComponent();
        _vm = vm;
        _player = player;
        BindingContext = vm;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // 把页面的 MediaElement 挂载给播放服务（iOS 底层 AVPlayer）
        ((AudioPlayerService)_player).Attach(Player);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        // 允许后台播放：卸载控件引用但不停播（AVPlayer 会话继续）
        ((AudioPlayerService)_player).Attach(null);
    }
}
