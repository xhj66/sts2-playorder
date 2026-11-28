using PlayOrder.Core;

namespace PlayOrder.IO;

public sealed class PlanStore
{
    private readonly PlayOrderConfig _config;

    public PlanStore(PlayOrderConfig config)
    {
        _config = config;
        PlayOrderPaths.EnsureAll();
    }

    public PlayOrderPlan Current { get; set; } = new();

    public string? LastError { get; private set; }

    public bool LoadCurrent()
    {
        if (!File.Exists(PlayOrderPaths.PlanPath))
        {
            Current = new PlayOrderPlan();
            return true;
        }

        var text = File.ReadAllText(PlayOrderPaths.PlanPath);
        if (text.Contains("sts2.playorder/v1", StringComparison.OrdinalIgnoreCase))
        {
            BackupV1AndReset();
            return false;
        }

        var result = PlanParser.Parse(text);
        if (!result.Ok)
        {
            LastError = string.Join("\n", result.Errors);
            Log.Warn($"读取 plan.json 失败：{LastError}");
            return false;
        }

        Current = result.Plan!;
        LastError = null;
        return true;
    }

    private void BackupV1AndReset()
    {
        try
        {
            var backup = Path.Combine(
                Path.GetDirectoryName(PlayOrderPaths.PlanPath)!,
                $"plan.v1.backup-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Move(PlayOrderPaths.PlanPath, backup, overwrite: false);
            Current = new PlayOrderPlan();
            SaveCurrent();
            LastError = $"旧版 v1 牌序已备份为 {Path.GetFileName(backup)}，已创建空的 v2 牌序。请手动迁移旧牌序。";
            Log.Warn(LastError);
        }
        catch (Exception ex)
        {
            LastError = "旧版 v1 牌序无法迁移：" + ex.Message;
            Log.Warn(LastError);
        }
    }

    public void SaveCurrent()
    {
        try
        {
            File.WriteAllText(PlayOrderPaths.PlanPath, PlanSerializer.Serialize(Current));
        }
        catch (Exception ex)
        {
            Log.Warn($"保存 plan.json 失败：{ex.Message}");
        }
    }

    public bool ImportText(string text, out string error)
    {
        var result = PlanParser.Parse(text);
        if (!result.Ok)
        {
            error = string.Join("\n", result.Errors);
            LastError = error;
            return false;
        }

        Current = result.Plan!;
        error = "";
        LastError = null;
        SaveCurrent();
        Log.Info($"导入牌序成功：{Current.Steps.Count} 步");
        return true;
    }

    public bool ImportFile(string path, out string error)
    {
        try
        {
            var text = File.ReadAllText(path);
            var ok = ImportText(text, out error);
            if (ok) Log.Info($"从文件导入牌序：{path}");
            return ok;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            LastError = error;
            return false;
        }
    }

    public string? FindNewestInboxFile()
    {
        try
        {
            Directory.CreateDirectory(PlayOrderPaths.InboxDir);
            return Directory.EnumerateFiles(PlayOrderPaths.InboxDir, "*.json")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    public string PlansDir => PlayOrderPaths.PlansDir;

    public bool SaveNamed(string name, out string storedName, out string error)
    {
        error = "";
        storedName = SafeName(name);
        try
        {
            Directory.CreateDirectory(PlayOrderPaths.PlansDir);
            File.WriteAllText(Path.Combine(PlayOrderPaths.PlansDir, storedName + ".json"), PlanSerializer.Serialize(Current));
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Warn($"另存为失败：{ex.Message}");
            return false;
        }
    }

    public bool ExistsNamed(string name) => File.Exists(NamedPath(name));

    public bool DeleteNamed(string name, out string error)
    {
        error = "";
        try
        {
            var path = NamedPath(name);
            if (!File.Exists(path))
            {
                error = "文件不存在";
                return false;
            }
            // 软删除：移到 plans\_trash\，误删可以手动拿回来
            var trash = Path.Combine(PlayOrderPaths.PlansDir, "_trash");
            Directory.CreateDirectory(trash);
            var target = Path.Combine(trash, $"{Path.GetFileNameWithoutExtension(path)}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Move(path, target, overwrite: true);
            Log.Info($"删除方案（已移入 _trash）：{path} -> {target}");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Warn($"删除方案失败：{ex.Message}");
            return false;
        }
    }

    /// <summary>清空/覆盖前把当前 plan.json 备份到 plans\_trash\。</summary>
    public string? BackupCurrent(string reason)
    {
        try
        {
            if (!File.Exists(PlayOrderPaths.PlanPath)) return null;
            var trash = Path.Combine(PlayOrderPaths.PlansDir, "_trash");
            Directory.CreateDirectory(trash);
            var target = Path.Combine(trash, $"plan-{reason}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Copy(PlayOrderPaths.PlanPath, target, overwrite: true);
            Log.Info($"已备份当前牌序：{target}");
            return target;
        }
        catch (Exception ex)
        {
            Log.Warn($"备份当前牌序失败：{ex.Message}");
            return null;
        }
    }

    public bool RenameNamed(string oldName, string newName, out string error)
    {
        error = "";
        try
        {
            var from = NamedPath(oldName);
            var to = NamedPath(newName);
            if (!File.Exists(from))
            {
                error = "原方案文件不存在";
                return false;
            }
            if (File.Exists(to))
            {
                error = "目标方案已存在";
                return false;
            }
            File.Move(from, to);
            Log.Info($"重命名方案：{from} -> {to}");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Warn($"重命名方案失败：{ex.Message}");
            return false;
        }
    }

    private static string NamedPath(string name) =>
        Path.Combine(PlayOrderPaths.PlansDir, SafeName(name) + ".json");

    private static string SafeName(string name)
    {
        var file = Path.GetFileName((name ?? "").Trim());
        var cleaned = string.Join("_", file.Split(Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned is "." or "..") cleaned = "plan";
        return cleaned;
    }

    public IReadOnlyList<string> ListNamed()
    {
        try
        {
            Directory.CreateDirectory(PlayOrderPaths.PlansDir);
            return Directory.EnumerateFiles(PlayOrderPaths.PlansDir, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => n != null)
                .Select(n => n!)
                .OrderBy(n => n)
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public bool LoadNamed(string name, out string error)
    {
        var path = Path.Combine(PlayOrderPaths.PlansDir, name + ".json");
        return ImportFile(path, out error);
    }

    public bool AutoImportInboxIfAny(out string loadedPath)
    {
        loadedPath = "";
        if (!_config.AutoImportInbox) return false;
        var file = FindNewestInboxFile();
        if (file == null) return false;
        var write = File.GetLastWriteTimeUtc(file);
        if (write <= _lastInboxWrite) return false;
        _lastInboxWrite = write;
        if (!ImportFile(file, out var error))
        {
            Log.Warn($"inbox 文件导入失败：{error}");
            return false;
        }
        loadedPath = file;
        return true;
    }

    private DateTime _lastInboxWrite = DateTime.MinValue;
}
