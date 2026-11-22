using System.Text.Json;

namespace PlayOrder;

public sealed class PlayOrderConfig
{
    public string ToggleEditor { get; set; } = "F6";
    public string Run { get; set; } = "F7";
    public string Stop { get; set; } = "F9";
    public string Snapshot { get; set; } = "F10";
    public string ImportClipboard { get; set; } = "F11";

    public int StepDelayMs { get; set; } = 250;
    public int ActionTimeoutSec { get; set; } = 45;
    public int TurnTimeoutSec { get; set; } = 180;
    public int ChoiceTimeoutSec { get; set; } = 20;

    public string FontFamily { get; set; } = "Microsoft YaHei UI";

    public bool AutoImportInbox { get; set; } = true;
    public int InboxPollMs { get; set; } = 1000;

    public bool InstallSelectorAlways { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static PlayOrderConfig Load()
    {
        try
        {
            if (File.Exists(PlayOrderPaths.ConfigPath))
            {
                var json = File.ReadAllText(PlayOrderPaths.ConfigPath);
                var config = JsonSerializer.Deserialize<PlayOrderConfig>(json, JsonOptions);
                if (config != null)
                {
                    config.Clamp();
                    return config;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"读取 config.json 失败，使用默认配置：{ex.Message}");
        }

        var created = new PlayOrderConfig();
        try
        {
            Directory.CreateDirectory(PlayOrderPaths.Root);
            File.WriteAllText(PlayOrderPaths.ConfigPath, JsonSerializer.Serialize(created, JsonOptions));
        }
        catch (Exception ex)
        {
            Log.Warn($"写入默认 config.json 失败：{ex.Message}");
        }
        return created;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(PlayOrderPaths.Root);
            File.WriteAllText(PlayOrderPaths.ConfigPath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex)
        {
            Log.Warn($"保存 config.json 失败：{ex.Message}");
        }
    }

    private void Clamp()
    {
        if (StepDelayMs < 0) StepDelayMs = 0;
        if (StepDelayMs > 10000) StepDelayMs = 10000;
        if (ActionTimeoutSec < 5) ActionTimeoutSec = 5;
        if (ActionTimeoutSec > 600) ActionTimeoutSec = 600;
        if (TurnTimeoutSec < 10) TurnTimeoutSec = 10;
        if (TurnTimeoutSec > 1800) TurnTimeoutSec = 1800;
        if (ChoiceTimeoutSec < 0) ChoiceTimeoutSec = 0;
        if (ChoiceTimeoutSec > 300) ChoiceTimeoutSec = 300;
        if (InboxPollMs < 200) InboxPollMs = 200;
    }
}

public static class PlayOrderPaths
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SlayTheSpire2",
        "PlayOrder");

    public static string ConfigPath => Path.Combine(Root, "config.json");
    public static string PlanPath => Path.Combine(Root, "plan.json");
    public static string PlansDir => Path.Combine(Root, "plans");
    public static string InboxDir => Path.Combine(Root, "inbox");
    public static string ExportsDir => Path.Combine(Root, "exports");
    public static string LogPath => Path.Combine(Root, "logs", "playorder.log");

    public static void EnsureAll()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(PlansDir);
        Directory.CreateDirectory(InboxDir);
        Directory.CreateDirectory(ExportsDir);
        Directory.CreateDirectory(Path.Combine(Root, "logs"));
    }
}
