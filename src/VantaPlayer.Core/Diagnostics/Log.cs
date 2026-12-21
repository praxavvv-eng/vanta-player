using System.Text;

namespace VantaPlayer.Core.Diagnostics;

/// <summary>
/// Tiny thread-safe file logger. Detailed diagnostics go to the local log folder;
/// users only ever see friendly messages in the UI.
/// </summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _file;

    public static string? CurrentFile => _file;

    public static void Init(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            _file = Path.Combine(directory, $"vanta-{DateTime.Now:yyyyMMdd}.log");
            Cleanup(directory);
            Info("---- Aven Video Player log started ----");
        }
        catch
        {
            _file = null; // logging must never break the app
        }
    }

    public static void Info(string message) => Write("INFO ", message, null);
    public static void Warn(string message, Exception? ex = null) => Write("WARN ", message, ex);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        var file = _file;
        if (file == null) return;
        try
        {
            var sb = new StringBuilder();
            sb.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(" [").Append(level).Append("] ").Append(message);
            if (ex != null) sb.AppendLine().Append(ex);
            sb.AppendLine();
            lock (Gate) File.AppendAllText(file, sb.ToString());
        }
        catch
        {
            // ignore
        }
    }

    private static void Cleanup(string directory)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(directory, "vanta-*.log"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-14)) File.Delete(f);
        }
        catch
        {
            // ignore
        }
    }
}
