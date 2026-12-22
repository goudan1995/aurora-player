using AuroraPlayer.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace AuroraPlayer;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;

        UserAppTheme = AppTheme.Unset;
        MainPage = new AppShell();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = base.CreateWindow(activationState);
        window.Title = "Aurora";
        return window;
    }

    protected override async void OnStart()
    {
        base.OnStart();
        try
        {
            // 启动时初始化用户已导入的音源脚本（App 本身不内置任何音源）
            var sources = _services.GetRequiredService<ISourceManager>();
            await sources.InitializeAllAsync();
        }
        catch (Exception ex)
        {
            // 音源初始化失败不应阻断本地播放
            System.Diagnostics.Debug.WriteLine($"音源初始化失败：{ex.Message}");
        }
    }
}
