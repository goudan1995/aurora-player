using AuroraPlayer.Data;
using AuroraPlayer.Models;

namespace AuroraPlayer.Services;

/// <summary>本地音频扫描：读取用户选择的文件夹，解析标签，写入曲库。</summary>
public interface ILibraryScanner
{
    /// <summary>支持的音频扩展名。</summary>
    IReadOnlySet<string> SupportedExtensions { get; }

    /// <summary>扫描一个文件夹（非递归或递归），返回解析出的曲目。</summary>
    Task<List<Track>> ScanFolderAsync(string folderPath, bool recursive = true, CancellationToken ct = default);

    /// <summary>导入用户通过文件选择器选中的单个/多个文件。</summary>
    Task<List<Track>> ImportFilesAsync(IEnumerable<string> filePaths, CancellationToken ct = default);
}

public sealed class LibraryScanner : ILibraryScanner
{
    private static readonly HashSet<string> Exts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".m4a", ".aac", ".flac", ".ape", ".wav", ".aiff", ".alac", ".ogg", ".wma"
    };

    private readonly TrackRepository _repo;

    public LibraryScanner(TrackRepository repo) => _repo = repo;

    public IReadOnlySet<string> SupportedExtensions => Exts;

    public async Task<List<Track>> ScanFolderAsync(string folderPath, bool recursive = true, CancellationToken ct = default)
    {
        if (!Directory.Exists(folderPath)) return new List<Track>();

        var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        var files = Directory.EnumerateFiles(folderPath, "*", option)
            .Where(f => Exts.Contains(Path.GetExtension(f)));

        var tracks = new List<Track>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            tracks.Add(BuildTrackFromFile(file));
        }

        await _repo.UpsertAsync(tracks);
        return tracks;
    }

    public async Task<List<Track>> ImportFilesAsync(IEnumerable<string> filePaths, CancellationToken ct = default)
    {
        var tracks = new List<Track>();
        foreach (var path in filePaths)
        {
            ct.ThrowIfCancellationRequested();
            if (Exts.Contains(Path.GetExtension(path)))
                tracks.Add(BuildTrackFromFile(path));
        }
        await _repo.UpsertAsync(tracks);
        return tracks;
    }

    private static Track BuildTrackFromFile(string path)
    {
        var fileName = Path.GetFileNameWithoutExtension(path);
        var parts = fileName.Split(" - ", 2, StringSplitOptions.RemoveEmptyEntries);

        // 优先用 "艺术家 - 标题" 命名约定解析，否则退回文件名
        var (artist, title) = parts.Length == 2
            ? (parts[0].Trim(), parts[1].Trim())
            : ("未知艺术家", fileName);

        // 同目录同名 .lrc 作为歌词
        var coverPath = Path.Combine(Path.GetDirectoryName(path) ?? "", "cover.jpg");

        return new Track
        {
            Title = title,
            Artist = artist,
            Album = Path.GetFileName(Path.GetDirectoryName(path)) ?? "",
            LocalPath = path,
            CoverPath = File.Exists(coverPath) ? coverPath : "",
            Origin = TrackOrigin.Local,
            Duration = 0 // 实际时长由 MediaElement 加载后回填
        };
    }
}
