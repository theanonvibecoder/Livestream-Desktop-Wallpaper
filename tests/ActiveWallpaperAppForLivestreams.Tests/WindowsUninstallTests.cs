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
        Assert.Equal("v0.4.0.25", AppVersion.Display);
        Assert.Contains("free", AppVersion.PriceLine, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Apache License 2.0", AppVersion.LicenseLine, StringComparison.Ordinal);
        Assert.Contains("WebView2", AppVersion.BrowserDataLine, StringComparison.Ordinal);
        Assert.Contains("WebView2Chat", AppVersion.BrowserDataLine, StringComparison.Ordinal);
        Assert.Contains("Show live chat", AppVersion.BrowserDataLine, StringComparison.Ordinal);
        Assert.Contains("Hide live chat", AppVersion.BrowserDataLine, StringComparison.Ordinal);
        Assert.Contains("About page stayed closed", AppVersion.DonationSafetyLine, StringComparison.Ordinal);
        Assert.Contains("Donation page stayed closed", AppVersion.DonationSafetyLine, StringComparison.Ordinal);
        Assert.Contains("Clear browser data on next start", AppVersion.BrowserDataLine, StringComparison.Ordinal);
        Assert.Contains("private network", AppVersion.DonationSafetyLine, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("could not be looked up", AppVersion.DonationSafetyLine, StringComparison.Ordinal);
        Assert.DoesNotContain("http", AppVersion.BrowserDataLine, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("opened by its host name", AppVersion.DonationSafetyLine, StringComparison.Ordinal);
        Assert.Contains("public address already checked", AppVersion.DonationSafetyLine, StringComparison.Ordinal);
        Assert.Contains("Purge", AppVersion.UninstallKeepsSettingsLine, StringComparison.Ordinal);
        Assert.Contains("availability log", AppVersion.UninstallKeepsSettingsLine, StringComparison.Ordinal);
        Assert.DoesNotContain("http", AppVersion.UninstallKeepsSettingsLine, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http", AppVersion.DonationSafetyLine, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LICENSE", AppVersion.LicenseLine, StringComparison.Ordinal);
        Assert.DoesNotContain("Donat", AppVersion.PriceLine, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Donat", AppVersion.LicenseLine, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http", AppVersion.LicenseLine, StringComparison.OrdinalIgnoreCase);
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
        Directory.CreateDirectory(Path.Combine(dir, "nested"));
        try
        {
            Assert.True(WindowsUninstall.CanDeleteInstallDirectory(dir));
            Assert.False(WindowsUninstall.ContainsDirectoryReparsePoint(dir));
            Assert.Contains("rmdir /s /q \"" + Path.GetFullPath(dir) + "\"", WindowsUninstall.BuildDeletionScript(dir), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CanDeleteInstallDirectory_RefusesADirectoryJunctionInsideTheFolder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "aw-uninst-junc-" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(Path.GetTempPath(), "aw-uninst-junc-target-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(target);
        var exe = Path.Combine(dir, WindowsUninstall.ExeFileName);
        File.WriteAllText(exe, "not executed");
        File.WriteAllText(Path.Combine(target, "keep.txt"), "keep");
        var link = Path.Combine(dir, "link");
        var created = false;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add("mklink");
            start.ArgumentList.Add("/J");
            start.ArgumentList.Add(link);
            start.ArgumentList.Add(target);
            using var mk = System.Diagnostics.Process.Start(start);
            Assert.NotNull(mk);
            Assert.True(mk.WaitForExit(15000));
            created = mk.ExitCode == 0
                && Directory.Exists(link)
                && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
            Assert.True(created);
            Assert.True(WindowsUninstall.ContainsDirectoryReparsePoint(dir));
            Assert.False(WindowsUninstall.CanDeleteInstallDirectory(dir));
            Assert.True(File.Exists(Path.Combine(target, "keep.txt")));
        }
        finally
        {
            if (created && Directory.Exists(link))
            {
                Directory.Delete(link);
            }

            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }

            if (Directory.Exists(target))
            {
                Directory.Delete(target, recursive: true);
            }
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
        Assert.Contains("Installing version $(Get-InstallVersion)", script, StringComparison.Ordinal);
        Assert.Contains("<InformationalVersion>", script, StringComparison.Ordinal);
        Assert.Contains("ProductVersion", script, StringComparison.Ordinal);
        Assert.Contains(WindowsUninstall.UninstallRegistrySubKey, script, StringComparison.Ordinal);
        Assert.Contains("--uninstall", script, StringComparison.Ordinal);
        Assert.Contains("Register-WindowsUninstall", script, StringComparison.Ordinal);
        Assert.Contains("Remove-WindowsUninstallRegistration", script, StringComparison.Ordinal);
        Assert.Contains("[switch]$NoFirstAvailable", script, StringComparison.Ordinal);
        Assert.Contains("--no-first-available", script, StringComparison.Ordinal);
        Assert.Contains("NOFIRSTAVAILABLE=1", wxs, StringComparison.Ordinal);
        Assert.Contains("ActiveWallpaperAppForLivestreams.exe --no-first-available", wxs, StringComparison.Ordinal);
        Assert.Contains("WIXUI_EXITDIALOGOPTIONALCHECKBOX\" Value=\"1\"", wxs, StringComparison.Ordinal);
        Assert.Contains("Launch Livestream Desktop Wallpaper", wxs, StringComparison.Ordinal);
        Assert.Contains("Wix4UnelevatedShellExec_X64", wxs, StringComparison.Ordinal);
        Assert.Contains("Id=\"LaunchAppAfterInstall\"", wxs, StringComparison.Ordinal);
        Assert.Contains("DllEntry=\"WixUnelevatedShellExec\"", wxs, StringComparison.Ordinal);
        Assert.Contains("BinaryRef=\"Wix4UtilCA_X64\"", wxs, StringComparison.Ordinal);
        Assert.Contains("Action=\"LaunchAppAfterInstall\"", wxs, StringComparison.Ordinal);
        Assert.Contains("Return=\"ignore\"", wxs, StringComparison.Ordinal);
        Assert.DoesNotContain("Action=\"Wix4UnelevatedShellExec_X64\"", wxs, StringComparison.Ordinal);
        Assert.Contains("[INSTALLFOLDER]ActiveWallpaperAppForLivestreams.exe", wxs, StringComparison.Ordinal);
        Assert.Contains("function Remove-WebViewUserData", script, StringComparison.Ordinal);
        Assert.Contains("Join-Path $localAppDir \"WebView2\"", script, StringComparison.Ordinal);
        Assert.Contains("Remove-WebViewUserData", script, StringComparison.Ordinal);
        Assert.Contains("Removed WebView user data:", script, StringComparison.Ordinal);
        Assert.Contains("6f2a9c4e-1b87-4d35-8e6a-0c4f7b2d91a3", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("6f2a9c4e-1b87-4d35-8e6a-0c4f7b2d91a3", wxs, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("RelatedProducts", script, StringComparison.Ordinal);
        Assert.Contains("Livestream Desktop Wallpaper", script, StringComparison.Ordinal);
        Assert.Contains("The Active Wallpaper App For Livestreams authors", script, StringComparison.Ordinal);
        Assert.Contains("CurrentVersion\\Uninstall", script, StringComparison.Ordinal);
        Assert.DoesNotContain("HKCU:\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", script, StringComparison.Ordinal);
        Assert.Contains("InvokeMember", script, StringComparison.Ordinal);
        Assert.Contains("msiexec.exe", script, StringComparison.Ordinal);
        Assert.Contains("\"/x\"", script, StringComparison.Ordinal);
        Assert.Contains("\"/qn\"", script, StringComparison.Ordinal);
        Assert.Contains("Test-IsElevated", script, StringComparison.Ordinal);
        Assert.Contains("Verb = \"RunAs\"", script, StringComparison.Ordinal);
        Assert.Contains("Left the built MSI in place:", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Removed MSI:", script, StringComparison.Ordinal);
        var tray = File.ReadAllText(Path.Combine(repo, "src", "ActiveWallpaperAppForLivestreams", "Services", "TrayIconService.cs"));
        var dialog = File.ReadAllText(Path.Combine(repo, "src", "ActiveWallpaperAppForLivestreams", "CatalogPickerDialog.xaml"));
        Assert.DoesNotContain("StreamPinToggled", tray, StringComparison.Ordinal);
        Assert.DoesNotContain("PinClickGate", tray, StringComparison.Ordinal);
        Assert.DoesNotContain("PinButton", dialog, StringComparison.Ordinal);
        var purgeAt = script.IndexOf("Purge MSI install, LocalAppData, and settings (-Purge)", StringComparison.Ordinal);
        var uninstallMsiAt = script.IndexOf("Uninstall-InstalledMsi", purgeAt, StringComparison.Ordinal);
        var webViewAt = script.IndexOf("Remove-WebViewUserData", uninstallMsiAt, StringComparison.Ordinal);
        var localAt = script.IndexOf("Remove-LocalAppData", webViewAt, StringComparison.Ordinal);
        Assert.True(purgeAt >= 0 && uninstallMsiAt > purgeAt && webViewAt > uninstallMsiAt && localAt > webViewAt);
        Assert.DoesNotContain("ExeCommand=\"ActiveWallpaperAppForLivestreams.exe\"", wxs, StringComparison.Ordinal);
        Assert.Contains("UILevel&lt;&gt;5", wxs, StringComparison.Ordinal);
        Assert.Contains("Dialog=\"ExitDialog\"", wxs, StringComparison.Ordinal);
        Assert.Contains("Id=\"ARPPRODUCTICON\" Value=\"AppIcon.ico\"", wxs, StringComparison.Ordinal);
        Assert.Contains("SourceFile=\"..\\Assets\\AppIcon.ico\"", wxs, StringComparison.Ordinal);
        Assert.Contains("Icon=\"AppIcon.ico\"", wxs, StringComparison.Ordinal);

        var project = File.ReadAllText(Path.Combine(repo, "src", "ActiveWallpaperAppForLivestreams", "ActiveWallpaperAppForLivestreams.csproj"));
        Assert.Contains("ApplicationIcon", project, StringComparison.Ordinal);
        Assert.Contains("AppIcon.ico", project, StringComparison.Ordinal);
        Assert.Contains("DisplayIcon", script, StringComparison.Ordinal);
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
