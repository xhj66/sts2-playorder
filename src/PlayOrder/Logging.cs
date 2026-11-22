using System.Text;
using GameLog = MegaCrit.Sts2.Core.Logging.Log;

namespace PlayOrder;

public static class Log
{
    private static readonly object Gate = new();
    private static string? _filePath;

    public static void Init(string filePath)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            _filePath = filePath;
            Write("INFO", "PlayOrder log started");
        }
        catch
        {
            // logging must never break the mod
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERROR", message);

    private static void Write(string level, string message)
    {
        var line = $"[PlayOrder][{level}] {message}";
        try
        {
            if (level == "ERROR") GameLog.Error(line);
            else if (level == "WARN") GameLog.Warn(line);
            else GameLog.Info(line);
        }
        catch
        {
            // ignore
        }

        try
        {
            lock (Gate)
            {
                if (_filePath == null) return;
                File.AppendAllText(_filePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {line}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch
        {
            // ignore
        }
    }
}
