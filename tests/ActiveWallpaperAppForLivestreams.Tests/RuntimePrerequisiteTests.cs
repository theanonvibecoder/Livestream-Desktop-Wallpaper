using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class RuntimePrerequisiteTests
{
    [Fact]
    public void VersionFiles_StayOnTheCurrentDisplayVersion()
    {
        var repo = FindRepoRoot();
        Assert.Equal("v0.4.0.24", AppVersion.Display);
        Assert.Equal(AppVersion.Display, File.ReadAllText(Path.Combine(repo, "VERSION")).Trim());
        Assert.Contains("InformationalVersion>" + AppVersion.Display + "<", File.ReadAllText(Path.Combine(repo, "src", "ActiveWallpaperAppForLivestreams", "ActiveWallpaperAppForLivestreams.csproj")), StringComparison.Ordinal);
    }

    [Fact]
    public void MissingRuntimeMessages_NameTheRuntimeAndTheDownloadPage()
    {
        Assert.Contains(RuntimePrerequisitePrompt.WebView2RuntimeName, RuntimePrerequisitePrompt.WebView2MissingMessage, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.WebView2DownloadUrl, RuntimePrerequisitePrompt.WebView2MissingMessage, StringComparison.Ordinal);
        Assert.Contains("does not download or install", RuntimePrerequisitePrompt.WebView2MissingMessage, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.DesktopRuntimeName, RuntimePrerequisitePrompt.DesktopRuntimeMissingMessage, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.DesktopRuntimeDownloadUrl, RuntimePrerequisitePrompt.DesktopRuntimeMissingMessage, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.WebView2RuntimeName, RuntimePrerequisitePrompt.DesktopRuntimeMissingMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("http://", RuntimePrerequisitePrompt.WebView2MissingMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Startup_PromptsWhenWebView2IsMissing()
    {
        var repo = FindRepoRoot();
        var app = File.ReadAllText(Path.Combine(repo, "src", "ActiveWallpaperAppForLivestreams", "App.xaml.cs"));
        Assert.Contains("RuntimePrerequisitePrompt.IsWebView2RuntimeAvailable()", app, StringComparison.Ordinal);
        Assert.Contains("RuntimePrerequisitePrompt.WebView2MissingMessage", app, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.WebView2DownloadUrl, app, StringComparison.Ordinal);
        var promptAt = app.IndexOf("IsWebView2RuntimeAvailable", StringComparison.Ordinal);
        var trayAt = app.IndexOf("new TrayIconService()", StringComparison.Ordinal);
        Assert.True(promptAt >= 0 && trayAt > promptAt);
        Assert.Contains("_tray.UpdateLiveChat(false);", app, StringComparison.Ordinal);
    }

    [Fact]
    public void InstallChecks_NameMissingRuntimesAndDoNotDownloadThem()
    {
        var repo = FindRepoRoot();
        var script = File.ReadAllText(Path.Combine(repo, "scripts", "RuntimePrerequisites.ps1"));
        var dev = File.ReadAllText(Path.Combine(repo, "scripts", "Dev.ps1"));
        var wxs = File.ReadAllText(Path.Combine(repo, "packaging", "msi", "Package.wxs"));
        var build = File.ReadAllText(Path.Combine(repo, "packaging", "Build-Packages.ps1"));

        Assert.Contains("Assert-InstallRuntimes -DesktopRuntimeRequired", dev, StringComparison.Ordinal);
        Assert.Contains("RuntimePrerequisites.ps1", dev, StringComparison.Ordinal);
        Assert.Contains(".NET 8 Desktop Runtime", script, StringComparison.Ordinal);
        Assert.Contains("Microsoft Edge WebView2 Runtime", script, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.DesktopRuntimeDownloadUrl, script, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.WebView2DownloadUrl, script, StringComparison.Ordinal);
        Assert.Contains("does not download or install", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Invoke-WebRequest", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Start-BitsTransfer", script, StringComparison.Ordinal);

        Assert.Contains(".NET 8 Desktop Runtime is missing", wxs, StringComparison.Ordinal);
        Assert.Contains("Microsoft Edge WebView2 Runtime is missing", wxs, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.DesktopRuntimeDownloadUrl, wxs, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.WebView2DownloadUrl, wxs, StringComparison.Ordinal);
        Assert.Contains("Setup does not download or install those runtimes.", wxs, StringComparison.Ordinal);
        Assert.Contains("Microsoft.WindowsDesktop.App", wxs, StringComparison.Ordinal);
        Assert.Contains("CheckInstallRuntimes", wxs, StringComparison.Ordinal);
        Assert.Contains("Action=\"CheckInstallRuntimes\" After=\"CostFinalize\"", wxs, StringComparison.Ordinal);
        Assert.DoesNotContain("Action=\"CheckInstallRuntimes\" Before=\"CostFinalize\"", wxs, StringComparison.Ordinal);
        Assert.Contains("AW_MSI_UILEVEL=[UILevel]", wxs, StringComparison.Ordinal);
        Assert.Contains("$env:AW_MSI_UILEVEL", DecodeRuntimeCheck(wxs), StringComparison.Ordinal);
        Assert.DoesNotContain("[UILevel]\"", wxs, StringComparison.Ordinal);

        Assert.Contains("--self-contained false", build, StringComparison.Ordinal);
        Assert.Contains("--self-contained true", build, StringComparison.Ordinal);
        Assert.Contains("win-x64-self-contained.zip", build, StringComparison.Ordinal);
        Assert.Contains("win-x64-portable.zip", build, StringComparison.Ordinal);
    }

    [Fact]
    public void PrerequisiteScript_ReportsEachMissingRuntime()
    {
        var repo = FindRepoRoot();
        var script = Path.Combine(repo, "scripts", "RuntimePrerequisites.ps1");
        var command =
            ". '" + script.Replace("'", "''") + "'; " +
            "$both = Get-MissingRuntimeMessages -DesktopRuntimePresent $false -WebView2Present $false -DesktopRuntimeRequired; " +
            "$web = Get-MissingRuntimeMessages -DesktopRuntimePresent $true -WebView2Present $false -DesktopRuntimeRequired; " +
            "$none = Get-MissingRuntimeMessages -DesktopRuntimePresent $true -WebView2Present $true -DesktopRuntimeRequired; " +
            "$both; '---'; $web; '---'; $none.Count; '---'; " +
            "try { Assert-InstallRuntimes -DesktopRuntimeRequired; 'assert-present' } catch { 'assert-failed ' + $_.Exception.Message }";

        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "\\\"") + "\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        using var process = System.Diagnostics.Process.Start(start);
        Assert.NotNull(process);
        var output = process!.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit(30000);
        Assert.True(process.ExitCode == 0, error + output);
        Assert.Contains(".NET 8 Desktop Runtime is missing", output, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.DesktopRuntimeDownloadUrl, output, StringComparison.Ordinal);
        Assert.Contains("Microsoft Edge WebView2 Runtime is missing", output, StringComparison.Ordinal);
        Assert.Contains(RuntimePrerequisitePrompt.WebView2DownloadUrl, output, StringComparison.Ordinal);
        var parts = output.Split(new[] { "---" }, StringSplitOptions.None);
        Assert.True(parts.Length >= 3, output);
        Assert.Contains(".NET 8 Desktop Runtime is missing", parts[0], StringComparison.Ordinal);
        Assert.Contains("WebView2 Runtime is missing", parts[0], StringComparison.Ordinal);
        Assert.DoesNotContain(".NET 8 Desktop Runtime is missing", parts[1], StringComparison.Ordinal);
        Assert.Contains("WebView2 Runtime is missing", parts[1], StringComparison.Ordinal);
        Assert.Contains("0", parts[2], StringComparison.Ordinal);
        Assert.True(parts.Length >= 4, output);
        Assert.Contains("assert-present", parts[3], StringComparison.Ordinal);
        Assert.DoesNotContain("System.String[]", output, StringComparison.Ordinal);
    }

    [Fact]
    public void InstalledMachine_HasTheRuntimesThisAppUses()
    {
        Assert.True(RuntimePrerequisitePrompt.IsWebView2RuntimeAvailable());
    }

    private static string DecodeRuntimeCheck(string wxs)
    {
        const string marker = "-EncodedCommand ";
        var start = wxs.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidOperationException("The runtime check command is missing.");
        }

        start += marker.Length;
        var end = wxs.IndexOf("&quot;", start, StringComparison.Ordinal);
        return System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(wxs[start..end]));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "VERSION")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not find the repo root from " + AppContext.BaseDirectory);
    }
}
