using System.Collections.ObjectModel;
using AuroraPlayer.Models;
using AuroraPlayer.Sources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuroraPlayer.ViewModels;

/// <summary>音源管理页：导入脚本、启用/停用、刷新、删除。</summary>
public partial class SourcesViewModel : BaseViewModel
{
    private readonly ISourceManager _sources;

    [ObservableProperty]
    private ObservableCollection<SourceScript> scripts = new();

    [ObservableProperty]
    private string scriptUrl = "";

    [ObservableProperty]
    private string scriptBody = "";

    public SourcesViewModel(ISourceManager sources) => _sources = sources;

    public async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            Scripts = new ObservableCollection<SourceScript>(await _sources.GetScriptsAsync());
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>从粘贴的 URL 导入（App 不内置任何音源，全由用户提供）。</summary>
    [RelayCommand]
    private async Task ImportFromUrl()
    {
        if (string.IsNullOrWhiteSpace(ScriptUrl)) return;
        IsBusy = true;
        StatusMessage = "正在下载并校验音源脚本…";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var body = await http.GetStringAsync(ScriptUrl);
            var script = await _sources.ImportScriptAsync(body, ScriptUrl);
            StatusMessage = script.IsEnabled
                ? $"已导入并启用「{script.Name}」"
                : $"「{script.Name}」初始化失败，请检查脚本是否兼容";
            ScriptUrl = "";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"导入失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ImportFromText()
    {
        if (string.IsNullOrWhiteSpace(ScriptBody)) return;
        IsBusy = true;
        try
        {
            var script = await _sources.ImportScriptAsync(ScriptBody);
            StatusMessage = script.IsEnabled ? $"已导入「{script.Name}」" : "脚本初始化失败";
            ScriptBody = "";
            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task Toggle(SourceScript script)
    {
        await _sources.SetEnabledAsync(script.Id, !script.IsEnabled);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task Refresh(SourceScript script)
    {
        IsBusy = true;
        try
        {
            var updated = await _sources.RefreshScriptAsync(script.Id);
            StatusMessage = updated is null ? "该脚本没有来源 URL，无法刷新" : $"已刷新「{updated.Name}」";
            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task Delete(SourceScript script)
    {
        await _sources.DeleteScriptAsync(script.Id);
        await LoadAsync();
    }
}
