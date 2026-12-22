using AuroraPlayer.Data;
using AuroraPlayer.Services;
using AuroraPlayer.Sources;
using AuroraPlayer.ViewModels;
using AuroraPlayer.Views;
using CommunityToolkit.Maui;
using Microsoft.Extensions.Logging;

namespace AuroraPlayer;

/// <summary>
/// 应用入口：统一在这里注册依赖注入、图层与原生服务。
/// 采用构造函数注入，避免服务定位器反模式。
/// </summary>
public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSans");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                // 中文正文字体，避免系统字体在 iOS 上的字重跳变
                fonts.AddFont("NotoSansSC-Regular.ttf", "NotoSansSC");
            });

        // ---- 基础设施 ----
        builder.Services.AddSingleton<AppDatabase>();

        // ---- 数据仓储 ----
        builder.Services.AddSingleton<TrackRepository>();
        builder.Services.AddSingleton<PlaylistRepository>();
        builder.Services.AddSingleton<SourceRepository>();

        // ---- 领域服务 ----
        builder.Services.AddSingleton<ILibraryScanner, LibraryScanner>();
        builder.Services.AddSingleton<IAudioPlayer, AudioPlayerService>();
        builder.Services.AddSingleton<ISourceEngine, JavaScriptCoreSourceEngine>();
        builder.Services.AddSingleton<ISourceManager, SourceManager>();
        builder.Services.AddSingleton<IPlaylistImporter, PlaylistImporter>();
        builder.Services.AddSingleton<IRecommendationService, RecommendationService>();

        // ---- ViewModel ----
        builder.Services.AddTransient<LibraryViewModel>();
        builder.Services.AddTransient<PlaylistViewModel>();
        builder.Services.AddTransient<DiscoverViewModel>();
        builder.Services.AddTransient<SourcesViewModel>();
        builder.Services.AddTransient<PlayerViewModel>();

        // ---- 页面与路由 ----
        builder.Services.AddTransient<LibraryPage>();
        builder.Services.AddTransient<PlaylistPage>();
        builder.Services.AddTransient<DiscoverPage>();
        builder.Services.AddTransient<SourcesPage>();
        builder.Services.AddTransient<PlayerPage>();

        Routing.RegisterRoute(nameof(PlayerPage), typeof(PlayerPage));

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
