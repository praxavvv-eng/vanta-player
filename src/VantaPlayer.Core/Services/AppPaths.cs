namespace VantaPlayer.Core.Services;

/// <summary>User-local folders. Nothing is ever written next to the installed program files.</summary>
public static class AppPaths
{
    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VantaPlayer");

    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string CacheDir => Path.Combine(DataDir, "cache");
    public static string DatabasePath => Path.Combine(DataDir, "vanta.db");

    public static string ScreenshotDir
    {
        get
        {
            var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrEmpty(pictures)) pictures = DataDir;
            return Path.Combine(pictures, "VANTA Screenshots");
        }
    }

    public static void EnsureCreated()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(LogDir);
            Directory.CreateDirectory(CacheDir);
        }
        catch
        {
            // The app still starts; persistence falls back to memory.
        }
    }
}
