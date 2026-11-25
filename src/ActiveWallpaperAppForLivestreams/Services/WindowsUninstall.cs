using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Hooks so Windows can remove a portable install, and so an MSI uninstall can
/// ask the running wallpaper to quit before its files are deleted.
/// </summary>
public static class WindowsUninstall
{
    public const string SignalQuitArgument = "--signal-quit";
    public const string UninstallArgument = "--uninstall";
    public const string ShortcutFileName = "Livestream Desktop Wallpaper.lnk";

    /// <summary>Start menu and Startup shortcut left by builds that used the previous display name.</summary>
    public const string LegacyShortcutFileName = "Active Wallpaper App for Livestreams.lnk";
    public const string ExeFileName = "ActiveWallpaperAppForLivestreams.exe";

    /// <summary>
    /// Per-user Apps list entry written by Quick Install. Windows Settings runs
    /// <see cref="UninstallArgument"/> from this key.
    /// </summary>
    public const string UninstallRegistrySubKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ActiveWallpaperAppForLivestreams";

    public static readonly TimeSpan ProcessExitWait = TimeSpan.FromSeconds(15);

    public static bool IsSignalQuit(IEnumerable<string>? args) =>
        HasExactArgument(args, SignalQuitArgument, "/signal-quit");

    public static bool IsProductUninstall(IEnumerable<string>? args) =>
        HasExactArgument(args, UninstallArgument, "/uninstall");

    public static void SignalRunningInstanceAndWait()
    {
        try
        {
            using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, App.QuitEventName);
            quit.Set();
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not signal quit for uninstall: {ex.Message}");
        }

        WaitForOtherWallpaperProcesses(ProcessExitWait);
    }

    public static void RemoveInstalledProduct(string installDirectory)
    {
        // Program Files belongs to the MSI. That uninstall path uses --signal-quit only.
        if (!CanDeleteInstallDirectory(installDirectory))
        {
            AppLog.Warn($"Windows uninstall left '{installDirectory}' in place.");
            return;
        }

        SignalRunningInstanceAndWait();
        RemoveMatchingShortcuts(installDirectory, PerUserShortcutPaths());
        RemoveRegistration();
        ScheduleInstallDirectoryDeletion(installDirectory);
    }

    public static IReadOnlyList<string> PerUserShortcutPaths()
    {
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        var startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        return new[]
        {
            Path.Combine(programs, ShortcutFileName),
            Path.Combine(startup, ShortcutFileName),
            Path.Combine(programs, LegacyShortcutFileName),
            Path.Combine(startup, LegacyShortcutFileName),
        };
    }

    public static bool ShortcutTargetsInstall(string? targetPath, string installDirectory)
    {
        if (string.IsNullOrWhiteSpace(targetPath) || string.IsNullOrWhiteSpace(installDirectory))
        {
            return false;
        }

        string target;
        string root;
        try
        {
            target = Path.GetFullPath(targetPath);
            root = Path.GetFullPath(installDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return false;
        }

        return target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public static bool CanDeleteInstallDirectory(string installDirectory)
    {
        if (string.IsNullOrWhiteSpace(installDirectory) || HasUnsafeDeletionCharacter(installDirectory))
        {
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(installDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return false;
        }

        if (full.Length <= 3 || HasUnsafeDeletionCharacter(full))
        {
            return false;
        }

        foreach (var blocked in BlockedDeletionRoots())
        {
            if (IsSameOrUnder(full, blocked))
            {
                return false;
            }
        }

        if (IsSensitiveDeletionRoot(full))
        {
            return false;
        }

        try
        {
            if (Directory.Exists(full)
                && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }
        }
        catch (Exception)
        {
            return false;
        }

        if (!File.Exists(Path.Combine(full, ExeFileName)))
        {
            return false;
        }

        // rmdir /s follows a directory junction and deletes the target. Leave the folder in place.
        return !ContainsDirectoryReparsePoint(full);
    }

    internal static bool ContainsDirectoryReparsePoint(string directory)
    {
        var pending = new Stack<string>();
        pending.Push(directory);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            IEnumerable<string> children;
            try
            {
                children = Directory.EnumerateDirectories(current);
            }
            catch (Exception)
            {
                return true;
            }

            foreach (var child in children)
            {
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(child);
                }
                catch (Exception)
                {
                    return true;
                }

                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }

                pending.Push(child);
            }
        }

        return false;
    }

    /// <summary>Cmd metacharacters stay out of the delayed rmdir script, including inside quotes.</summary>
    internal static bool HasUnsafeDeletionCharacter(string path) =>
        path.IndexOfAny(['"', '%', '&', '|', '<', '>', '^', '!', '\'', '`', '\r', '\n']) >= 0;

    /// <summary>The folder itself, not a portable directory placed inside it.</summary>
    internal static bool IsSensitiveDeletionRoot(string fullPath)
    {
        string full;
        try
        {
            full = Path.GetFullPath(fullPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return true;
        }

        foreach (var root in SensitiveDeletionRoots())
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            string normalized;
            try
            {
                normalized = Path.GetFullPath(root)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch (Exception)
            {
                continue;
            }

            if (full.Equals(normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static string BuildDeletionScript(string directory)
    {
        if (HasUnsafeDeletionCharacter(directory))
        {
            throw new ArgumentException("Install directory has a character the uninstall script cannot quote.", nameof(directory));
        }

        var full = Path.GetFullPath(directory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (HasUnsafeDeletionCharacter(full))
        {
            throw new ArgumentException("Install directory has a character the uninstall script cannot quote.", nameof(directory));
        }

        return "@echo off\r\n"
            + "ping 127.0.0.1 -n 3 >nul\r\n"
            + "rmdir /s /q \"" + full + "\"\r\n"
            + "del \"%~f0\"\r\n";
    }

    internal static void RemoveMatchingShortcuts(string installDirectory, IEnumerable<string> shortcutPaths)
    {
        foreach (var shortcutPath in shortcutPaths)
        {
            if (string.IsNullOrWhiteSpace(shortcutPath) || !File.Exists(shortcutPath))
            {
                continue;
            }

            var target = ReadShortcutTarget(shortcutPath);
            if (!ShortcutTargetsInstall(target, installDirectory))
            {
                continue;
            }

            try
            {
                File.Delete(shortcutPath);
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Could not remove shortcut '{shortcutPath}': {ex.Message}");
            }
        }
    }

    internal static void RemoveRegistration()
    {
        try
        {
            DeleteRegistrationKey(Registry.CurrentUser, UninstallRegistrySubKey);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not remove the Windows uninstall entry: {ex.Message}");
        }
    }

    internal static void DeleteRegistrationKey(RegistryKey root, string subKey)
    {
        root.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
    }

    internal static void ScheduleInstallDirectoryDeletion(string installDirectory)
    {
        if (!CanDeleteInstallDirectory(installDirectory))
        {
            AppLog.Warn($"Skipped deleting install directory '{installDirectory}'.");
            return;
        }

        var directory = Path.GetFullPath(installDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var scriptPath = Path.Combine(Path.GetTempPath(), "aw-uninstall-" + Guid.NewGuid().ToString("N") + ".cmd");
        try
        {
            File.WriteAllText(scriptPath, BuildDeletionScript(directory));
            Process.Start(new ProcessStartInfo
            {
                FileName = scriptPath,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not schedule removal of '{directory}': {ex.Message}");
            try
            {
                if (File.Exists(scriptPath))
                {
                    File.Delete(scriptPath);
                }
            }
            catch
            {
                // The script is in the temp folder and removes itself when it runs.
            }
        }
    }

    internal static int CountOtherWallpaperProcesses()
    {
        var name = Process.GetCurrentProcess().ProcessName;
        var current = Environment.ProcessId;
        try
        {
            var count = 0;
            foreach (var process in Process.GetProcessesByName(name))
            {
                try
                {
                    if (process.Id != current)
                    {
                        count++;
                    }
                }
                finally
                {
                    process.Dispose();
                }
            }

            return count;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not look for a running wallpaper during uninstall: {ex.Message}");
            return 0;
        }
    }

    private static void WaitForOtherWallpaperProcesses(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (CountOtherWallpaperProcesses() == 0)
            {
                return;
            }

            Thread.Sleep(250);
        }
    }

    private static bool HasExactArgument(IEnumerable<string>? args, string dashed, string slashed)
    {
        if (args is null)
        {
            return false;
        }

        foreach (var arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            var trimmed = arg.Trim();
            if (trimmed.Equals(dashed, StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals(slashed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? ReadShortcutTarget(string shortcutPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return null;
            }

            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic shortcut = shell.CreateShortcut(shortcutPath);
                return (string?)shortcut.TargetPath;
            }
            finally
            {
                if (shell is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read shortcut '{shortcutPath}': {ex.Message}");
            return null;
        }
    }

    private static IEnumerable<string> BlockedDeletionRoots()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.System);
    }

    private static IEnumerable<string> SensitiveDeletionRoots()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile))
        {
            yield return Path.Combine(profile, "Downloads");
        }
    }

    private static bool IsSameOrUnder(string path, string root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return false;
        }

        string full;
        string baseRoot;
        try
        {
            full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            baseRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return false;
        }

        return full.Equals(baseRoot, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(baseRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
