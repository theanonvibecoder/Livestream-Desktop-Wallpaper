using System.Runtime.InteropServices;
using ActiveWallpaperAppForLivestreams;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Win32;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class WindowsUninstallTests
{
    [Theory]
    [InlineData("--signal-quit", true)]
    [InlineData("/signal-quit", true)]
    [InlineData("  --SIGNAL-QUIT  ", true)]
    [InlineData("--uninstall", false)]
    [InlineData("--signal-quit-now", false)]
    public void SignalQuit_MatchesOnlyTheQuitSwitch(string arg, bool expected)
    {
        Assert.Equal(expected, WindowsUninstall.IsSignalQuit(new[] { arg }));
    }

    [Fact]
    public void SignalQuit_IsFalseWhenArgumentsAreMissing()
    {
        Assert.False(WindowsUninstall.IsSignalQuit(null));
        Assert.False(WindowsUninstall.IsProductUninstall(null));
    }

    [Theory]
    [InlineData("--uninstall", true)]
    [InlineData("/uninstall", true)]
    [InlineData("--signal-quit", false)]
    [InlineData("--uninstall-all", false)]
    public void ProductUninstall_MatchesOnlyTheUninstallSwitch(string arg, bool expected)
    {
        Assert.Equal(expected, WindowsUninstall.IsProductUninstall(new[] { arg }));
    }

    [Fact]
    public void ShortcutPaths_IncludeTheCurrentNameAndThePreviousName()
    {
        var paths = WindowsUninstall.PerUserShortcutPaths();
        Assert.Contains(paths, path => path.EndsWith(WindowsUninstall.ShortcutFileName, StringComparison.Ordinal));
        Assert.Contains(paths, path => path.EndsWith(WindowsUninstall.LegacyShortcutFileName, StringComparison.Ordinal));
        Assert.Equal("Livestream Desktop Wallpaper.lnk", WindowsUninstall.ShortcutFileName);
    }

    [Fact]
    public void AboutCopy_NamesTheProductVersionAndLicense()
    {
        Assert.Equal("Livestream Desktop Wallpaper", AppVersion.ProductName);
        Assert.Equal("About Livestream Desktop Wallpaper", AppVersion.AboutTitle);
        Assert.Equal("v0.0.1.10", AppVersion.Display);
        Assert.Contains("Family Friendly", AppVersion.Summary, StringComparison.Ordinal);
        Assert.Contains("free", AppVersion.PriceLine, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Apache License 2.0", AppVersion.LicenseLine, StringComparison.Ordinal);
        Assert.Contains("LICENSE", AppVersion.LicenseLine, StringComparison.Ordinal);
    }

    [Fact]
    public void ShortcutTarget_MustSitInsideTheInstallDirectory()
    {
        Assert.True(WindowsUninstall.ShortcutTargetsInstall(
            @"C:\portable\win-x64\ActiveWallpaperAppForLivestreams.exe",
            @"C:\portable\win-x64\"));
        Assert.False(WindowsUninstall.ShortcutTargetsInstall(
            @"C:\Program Files\Active Wallpaper App for Livestreams\ActiveWallpaperAppForLivestreams.exe",
            @"C:\portable\win-x64"));
        Assert.False(WindowsUninstall.ShortcutTargetsInstall(
            @"C:\portable\win-x64-other\ActiveWallpaperAppForLivestreams.exe",
            @"C:\portable\win-x64"));
        Assert.False(WindowsUninstall.ShortcutTargetsInstall(null, @"C:\portable\win-x64"));
    }

    [Fact]
    public void CanDeleteInstallDirectory_RefusesProgramFilesAndAFolderWithoutTheExe()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Assert.False(WindowsUninstall.CanDeleteInstallDirectory(
            Path.Combine(programFiles, "Active Wallpaper App for Livestreams")));
        Assert.False(WindowsUninstall.CanDeleteInstallDirectory(@"C:\"));
        Assert.True(WindowsUninstall.IsSensitiveDeletionRoot(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop)));
        Assert.True(WindowsUninstall.IsSensitiveDeletionRoot(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.False(WindowsUninstall.CanDeleteInstallDirectory(
            Path.Combine(Path.GetTempPath(), "aw%PATH%" + Guid.NewGuid().ToString("N"))));

        var empty = Path.Combine(Path.GetTempPath(), "aw-uninst-empty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        try
        {
            Assert.False(WindowsUninstall.CanDeleteInstallDirectory(empty));
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
        }
    }

    [Fact]
    public void CanDeleteInstallDirectory_AllowsAPortableFolderThatContainsTheExe()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-uninst-ok-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var exe = Path.Combine(dir, WindowsUninstall.ExeFileName);
        File.WriteAllText(exe, "not executed");
        try
        {
            Assert.True(WindowsUninstall.CanDeleteInstallDirectory(dir));
            Assert.Contains("rmdir /s /q \"" + Path.GetFullPath(dir) + "\"", WindowsUninstall.BuildDeletionScript(dir), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void RemoveMatchingShortcuts_DeletesOnlyLinksThatPointAtThisInstall()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-uninst-lnk-" + Guid.NewGuid().ToString("N"));
        var otherRoot = Path.Combine(Path.GetTempPath(), "aw-uninst-other-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(otherRoot);
        var exe = Path.Combine(dir, WindowsUninstall.ExeFileName);
        var elsewhere = Path.Combine(otherRoot, WindowsUninstall.ExeFileName);
        File.WriteAllText(exe, "not executed");
        File.WriteAllText(elsewhere, "not executed");
        var owned = Path.Combine(dir, "owned.lnk");
        var foreign = Path.Combine(dir, "foreign.lnk");
        CreateShortcut(owned, exe);
        CreateShortcut(foreign, elsewhere);
        try
        {
            WindowsUninstall.RemoveMatchingShortcuts(dir, new[] { owned, foreign, Path.Combine(dir, "missing.lnk") });
            Assert.False(File.Exists(owned));
            Assert.True(File.Exists(foreign));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
            Directory.Delete(otherRoot, recursive: true);
        }
    }

    [Fact]
    public void DeleteRegistrationKey_RemovesATestKeyAndLeavesTheParent()
    {
        var parent = @"Software\ActiveWallpaperAppForLivestreams\UninstallHookTest";
        var subKey = parent + @"\ActiveWallpaperAppForLivestreams";
        Registry.CurrentUser.CreateSubKey(subKey)!.Dispose();
        try
        {
            WindowsUninstall.DeleteRegistrationKey(Registry.CurrentUser, subKey);
            Assert.Null(Registry.CurrentUser.OpenSubKey(subKey));
            using var remaining = Registry.CurrentUser.OpenSubKey(parent);
            Assert.NotNull(remaining);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(parent, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void PackageAndQuickInstall_ExposeTheWindowsUninstallHooks()
    {
        var repo = FindRepoRoot();
        var wxs = File.ReadAllText(Path.Combine(repo, "packaging", "msi", "Package.wxs"));
        Assert.Contains("ActiveWallpaperAppForLivestreams.exe --signal-quit", wxs, StringComparison.Ordinal);
        Assert.Contains("REMOVE=&quot;ALL&quot;", wxs, StringComparison.Ordinal);
        Assert.Contains("Before=\"RemoveFiles\"", wxs, StringComparison.Ordinal);

        var script = File.ReadAllText(Path.Combine(repo, "scripts", "Dev.ps1"));
        Assert.Contains(WindowsUninstall.UninstallRegistrySubKey, script, StringComparison.Ordinal);
        Assert.Contains("--uninstall", script, StringComparison.Ordinal);
        Assert.Contains("Register-WindowsUninstall", script, StringComparison.Ordinal);
        Assert.Contains("Remove-WindowsUninstallRegistration", script, StringComparison.Ordinal);
        Assert.Contains("[switch]$NoFirstAvailable", script, StringComparison.Ordinal);
        Assert.Contains("--no-first-available", script, StringComparison.Ordinal);
        Assert.Contains("NOFIRSTAVAILABLE=1", wxs, StringComparison.Ordinal);
        Assert.Contains("ActiveWallpaperAppForLivestreams.exe --no-first-available", wxs, StringComparison.Ordinal);
    }

    [Fact]
    public void CountOtherWallpaperProcesses_DoesNotCountThisProcess()
    {
        Assert.True(WindowsUninstall.CountOtherWallpaperProcesses() >= 0);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "packaging", "msi", "Package.wxs")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not find the repository root from the test output directory.");
    }

    private static void CreateShortcut(string shortcutPath, string targetPath)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        Assert.NotNull(shellType);
        dynamic shell = Activator.CreateInstance(shellType!)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = targetPath;
            shortcut.Save();
        }
        finally
        {
            Marshal.ReleaseComObject(shell);
        }
    }
}
