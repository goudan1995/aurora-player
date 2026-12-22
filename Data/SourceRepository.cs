using AuroraPlayer.Models;

namespace AuroraPlayer.Data;

public sealed class SourceRepository
{
    private readonly AppDatabase _db;

    public SourceRepository(AppDatabase db) => _db = db;

    public Task<List<SourceScript>> GetAllAsync()
        => _db.ReadAsync(() =>
            _db.Connection.Table<SourceScript>().OrderBy(s => s.Priority).ToList());

    public Task<List<SourceScript>> GetEnabledAsync()
        => _db.ReadAsync(() =>
            _db.Connection.Table<SourceScript>()
                .Where(s => s.IsEnabled)
                .OrderBy(s => s.Priority)
                .ToList());

    public Task<SourceScript?> GetByIdAsync(string id)
        => _db.ReadAsync(() => _db.Connection.Table<SourceScript>().FirstOrDefault(s => s.Id == id));

    public Task UpsertAsync(SourceScript script)
        => _db.WriteAsync(() =>
        {
            var existing = _db.Connection.Table<SourceScript>().FirstOrDefault(s => s.Id == script.Id);
            if (existing is null) _db.Connection.Insert(script);
            else _db.Connection.Update(script);
            return 0;
        });

    public Task DeleteAsync(SourceScript script)
        => _db.WriteAsync(() =>
        {
            _db.Connection.Delete(script);
            // 脚本正文文件也一并删除
            var path = Path.Combine(_db.ScriptsDirectory, script.FileName);
            if (File.Exists(path)) File.Delete(path);
            return 0;
        });

    /// <summary>读取脚本正文（UTF-8）。文件不存在返回 null。</summary>
    public Task<string?> ReadScriptBodyAsync(SourceScript script)
        => _db.ReadAsync(() =>
        {
            var path = Path.Combine(_db.ScriptsDirectory, script.FileName);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        });

    /// <summary>保存脚本正文到 AppData，文件名用脚本 ID，避免重名冲突。</summary>
    public Task<string> SaveScriptBodyAsync(string scriptId, string body)
        => _db.WriteAsync(() =>
        {
            var fileName = $"{scriptId}.js";
            var path = Path.Combine(_db.ScriptsDirectory, fileName);
            File.WriteAllText(path, body, System.Text.Encoding.UTF8);
            return fileName;
        });
}
