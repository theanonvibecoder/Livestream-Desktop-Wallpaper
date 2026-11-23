using System.Diagnostics;
using System.IO;

namespace ActiveWallpaperAppForLivestreams.Services;

public static class AppLog
{
    private const long MaxLogBytes = 2 * 1024 * 1024;
    private static readonly object Gate = new();
    private static readonly string LogPath;
    private static int _writesSinceSizeCheck;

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
                _writesSinceSizeCheck++;
                if (_writesSinceSizeCheck >= 32)
                {
                    _writesSinceSizeCheck = 0;
                    RotateIfNeeded_NoLock();
                }
            }
            catch
            {
                // Avoid throwing from logging.
            }
        }
    }

    private static void RotateIfNeeded_NoLock()
    {
        try
        {
            var info = new FileInfo(LogPath);
            if (!info.Exists || info.Length < MaxLogBytes)
            {
                return;
            }

            var archive = LogPath + ".1";
            if (File.Exists(archive))
            {
                File.Delete(archive);
            }

            File.Move(LogPath, archive);
        }
        catch
        {
            // Rotation is best-effort.
        }
    }
}
