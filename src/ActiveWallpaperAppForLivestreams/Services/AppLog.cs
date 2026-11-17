using System.Diagnostics;
using System.IO;

namespace ActiveWallpaperAppForLivestreams.Services;

public static class AppLog
{
    private static readonly object Gate = new();
    private static readonly string LogPath;

    static AppLog()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ActiveWallpaperAppForLivestreams");
        Directory.CreateDirectory(folder);
        LogPath = Path.Combine(folder, "app.log");
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null)
    {
        var detail = ex is null ? message : $"{message} {ex.GetType().Name}: {ex.Message}";
        Write("ERROR", detail);
    }

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
        Debug.WriteLine(line);
        lock (Gate)
        {
            try
            {
                File.AppendAllText(LogPath, line + Environment.NewLine);
            }
            catch
            {
                // Avoid throwing from logging.
            }
        }
    }
}
