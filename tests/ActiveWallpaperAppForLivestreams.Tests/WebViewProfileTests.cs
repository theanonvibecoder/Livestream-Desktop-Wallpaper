using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class WebViewProfileTests
{
    [Fact]
    public void TryDeleteUserData_RemovesANormalWebViewFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "aw-webview-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, WebViewProfile.FolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "cache.bin"), "cache");
        try
        {
            Assert.True(WebViewProfile.TryDeleteUserData(folder, out var detail));
            Assert.Contains("Cleared", detail, StringComparison.Ordinal);
            Assert.False(Directory.Exists(folder));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void TryDeleteUserData_TreatsAMissingFolderAsCleared()
    {
        var folder = Path.Combine(Path.GetTempPath(), "aw-webview-missing-" + Guid.NewGuid().ToString("N"), WebViewProfile.FolderName);
        Assert.True(WebViewProfile.TryDeleteUserData(folder, out _));
    }

    [Fact]
    public void TryClearBrowserData_RemovesTheChatFolderToo()
    {
        var root = Path.Combine(Path.GetTempPath(), "aw-webview-both-" + Guid.NewGuid().ToString("N"));
        var wallpaper = Path.Combine(root, WebViewProfile.FolderName);
        var chat = Path.Combine(root, LiveChatPolicy.UserDataFolderName);
        Directory.CreateDirectory(wallpaper);
        Directory.CreateDirectory(chat);
        File.WriteAllText(Path.Combine(wallpaper, "cache.bin"), "cache");
        File.WriteAllText(Path.Combine(chat, "cookies.bin"), "cookies");
        try
        {
            Assert.True(WebViewProfile.TryClearBrowserData(wallpaper, chat, out var detail));
            Assert.Contains("Cleared", detail, StringComparison.Ordinal);
            Assert.False(Directory.Exists(wallpaper));
            Assert.False(Directory.Exists(chat));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void TryClearBrowserData_RemovesPerScreenPlaybackFoldersOnly()
    {
        var root = Path.Combine(Path.GetTempPath(), "aw-webview-screens-" + Guid.NewGuid().ToString("N"));
        var wallpaper = Path.Combine(root, WebViewProfile.FolderName);
        var chat = Path.Combine(root, LiveChatPolicy.UserDataFolderName);
        var screen = Path.Combine(root, "WebView2ScreenDISPLAY2");
        var other = Path.Combine(root, "WebView2Donation");
        var lookalike = Path.Combine(root, "WebView2Screen");
        Directory.CreateDirectory(wallpaper);
        Directory.CreateDirectory(chat);
        Directory.CreateDirectory(screen);
        Directory.CreateDirectory(other);
        Directory.CreateDirectory(lookalike);
        File.WriteAllText(Path.Combine(screen, "cache.bin"), "cache");
        File.WriteAllText(Path.Combine(other, "keep.bin"), "keep");
        try
        {
            Assert.True(WebViewProfile.TryClearBrowserData(wallpaper, chat, out var detail));
            Assert.Contains("per-screen", detail, StringComparison.OrdinalIgnoreCase);
            Assert.False(Directory.Exists(wallpaper));
            Assert.False(Directory.Exists(chat));
            Assert.False(Directory.Exists(screen));
            Assert.True(Directory.Exists(other));
            Assert.True(File.Exists(Path.Combine(other, "keep.bin")));
            Assert.True(Directory.Exists(lookalike));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void TryClearBrowserData_RefusesAChatFolderWithTheWrongName()
    {
        var root = Path.Combine(Path.GetTempPath(), "aw-webview-chat-other-" + Guid.NewGuid().ToString("N"));
        var wallpaper = Path.Combine(root, WebViewProfile.FolderName);
        var chat = Path.Combine(root, "OtherChat");
        Directory.CreateDirectory(wallpaper);
        Directory.CreateDirectory(chat);
        try
        {
            Assert.False(WebViewProfile.TryClearBrowserData(wallpaper, chat, out var detail));
            Assert.Contains("WebView2Chat", detail, StringComparison.Ordinal);
            Assert.True(Directory.Exists(chat));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void TryDeleteUserData_RefusesAFolderThatIsNotWebView2()
    {
        var folder = Path.Combine(Path.GetTempPath(), "aw-webview-other-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Assert.False(WebViewProfile.TryDeleteUserData(folder, out var detail));
            Assert.Contains("not WebView2", detail, StringComparison.Ordinal);
            Assert.True(Directory.Exists(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TryDeleteUserData_RefusesADirectoryJunction()
    {
        var root = Path.Combine(Path.GetTempPath(), "aw-webview-link-" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(Path.GetTempPath(), "aw-webview-target-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, WebViewProfile.FolderName);
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "keep.txt"), "keep");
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
            start.ArgumentList.Add(folder);
            start.ArgumentList.Add(target);
            using var mk = System.Diagnostics.Process.Start(start);
            Assert.NotNull(mk);
            Assert.True(mk.WaitForExit(15000));
            created = mk.ExitCode == 0 && Directory.Exists(folder);
            Assert.True(created);
            Assert.False(WebViewProfile.TryDeleteUserData(folder, out var detail));
            Assert.Contains("link", detail, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(Path.Combine(target, "keep.txt")));
        }
        finally
        {
            if (created && Directory.Exists(folder))
            {
                Directory.Delete(folder);
            }

            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }

            if (Directory.Exists(target))
            {
                Directory.Delete(target, recursive: true);
            }
        }
    }
}
