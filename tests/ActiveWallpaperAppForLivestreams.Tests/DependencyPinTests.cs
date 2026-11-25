using System.Diagnostics;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class DependencyPinTests
{
    [Fact]
    public async Task CheckDependenciesScript_AcceptsThePinnedProjects()
    {
        var root = FindRepoRoot();
        var script = Path.Combine(root, "scripts", "Check-Dependencies.ps1");
        var text = File.ReadAllText(script);
        Assert.Contains("net8.0-windows", text, StringComparison.Ordinal);
        Assert.Contains("Microsoft.Web.WebView2", text, StringComparison.Ordinal);
        Assert.Contains("1.0.4314.35", text, StringComparison.Ordinal);
        Assert.Contains("YouTubeUrlHelper", text, StringComparison.Ordinal);

        var appProject = File.ReadAllText(Path.Combine(
            root,
            "src",
            "ActiveWallpaperAppForLivestreams",
            "ActiveWallpaperAppForLivestreams.csproj"));
        Assert.Contains("<TargetFramework>net8.0-windows</TargetFramework>", appProject, StringComparison.Ordinal);
        Assert.Contains("Include=\"Microsoft.Web.WebView2\" Version=\"1.0.4314.35\"", appProject, StringComparison.Ordinal);

        var start = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("Bypass");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(script);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("powershell did not start");
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(60_000);
        await process.WaitForExitAsync(timeout.Token);
        var output = await stdoutTask + await stderrTask;
        Assert.True(process.ExitCode == 0, output);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "scripts", "Check-Dependencies.ps1"))
                && File.Exists(Path.Combine(dir.FullName, "src", "ActiveWallpaperAppForLivestreams", "App.xaml.cs")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not find the repo root from " + AppContext.BaseDirectory);
    }
}
