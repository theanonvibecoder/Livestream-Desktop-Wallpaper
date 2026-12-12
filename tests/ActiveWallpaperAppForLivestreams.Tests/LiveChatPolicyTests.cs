using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class LiveChatPolicyTests
{
    private const string VideoId = "dQw4w9WgXcQ";

    [Theory]
    [InlineData("https://www.youtube.com/live_chat?v=dQw4w9WgXcQ&is_popout=1", true)]
    [InlineData("https://youtube.com/live_chat?v=dQw4w9WgXcQ", true)]
    [InlineData("https://WWW.YOUTUBE.COM/live_chat?v=dQw4w9WgXcQ", true)]
    [InlineData("https://www.youtube.com/live_chat/?v=dQw4w9WgXcQ", true)]
    [InlineData("https://www.youtube.com/live_chat_replay?v=dQw4w9WgXcQ&is_popout=1", true)]
    [InlineData("https://youtube.com/live_chat_replay?v=dQw4w9WgXcQ", true)]
    [InlineData("https://www.youtube.com/live_chat", true)]
    [InlineData("about:blank", true)]
    [InlineData("http://www.youtube.com/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("http://youtube.com/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("file:///C:/chat.html", false)]
    [InlineData("file://www.youtube.com/live_chat", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("javascript:https://www.youtube.com/live_chat", false)]
    [InlineData("data:text/html,hello", false)]
    [InlineData("data:text/html,<script>alert(1)</script>", false)]
    [InlineData("about:srcdoc", false)]
    [InlineData("blob:https://www.youtube.com/live_chat", false)]
    [InlineData("ftp://www.youtube.com/live_chat", false)]
    [InlineData("https://m.youtube.com/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://music.youtube.com/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://www.youtube-nocookie.com/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://youtube-nocookie.com/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", false)]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", false)]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ", false)]
    [InlineData("https://accounts.google.com/signin", false)]
    [InlineData("https://consent.google.com/", false)]
    [InlineData("https://evil.example/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://www.youtube.com.evil.example/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://youtube.com.evil.example/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://notyoutube.com/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://www.youtube.com:444/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://user:pass@www.youtube.com/live_chat?v=dQw4w9WgXcQ", false)]
    [InlineData("https://www.youtube.com/live_chat/extra?v=dQw4w9WgXcQ", false)]
    [InlineData("https://www.youtube.com/live_chat_evil?v=dQw4w9WgXcQ", false)]
    [InlineData("https://www.youtube.com/live_chat?v=short", false)]
    [InlineData("https://www.youtube.com/live_chat?v=live_stream", false)]
    [InlineData("https://www.youtube.com/live_chat?v=dQw4w9WgXcQ&v=aaaaaaaaaaa", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void IsAllowedNavigation_AllowsOnlyHttpsYouTubeChat(string uri, bool expected)
    {
        Assert.Equal(expected, LiveChatPolicy.IsAllowedNavigation(uri));
    }

    [Fact]
    public void IsAllowedNavigation_RejectsNull()
    {
        Assert.False(LiveChatPolicy.IsAllowedNavigation(null));
    }

    [Fact]
    public void BuildChatUrl_StaysOnTheAllowList()
    {
        var live = LiveChatPolicy.BuildChatUrl(VideoId, replay: false);
        var replay = LiveChatPolicy.BuildChatUrl(VideoId, replay: true);
        Assert.Equal("https://www.youtube.com/live_chat?v=dQw4w9WgXcQ&is_popout=1", live);
        Assert.Equal("https://www.youtube.com/live_chat_replay?v=dQw4w9WgXcQ&is_popout=1", replay);
        Assert.True(LiveChatPolicy.IsAllowedNavigation(live));
        Assert.True(LiveChatPolicy.IsAllowedNavigation(replay));
        Assert.Null(LiveChatPolicy.BuildChatUrl("javascript:1", replay: false));
        Assert.Null(LiveChatPolicy.BuildChatUrl("../evil", replay: false));
        Assert.Null(LiveChatPolicy.BuildChatUrl("live_stream", replay: false));
    }

    [Fact]
    public void ResolveChatVideoId_UsesTheFollowedBroadcastOrTheWatchUrl()
    {
        Assert.Equal(
            VideoId,
            LiveChatPolicy.ResolveChatVideoId(false, false, VideoId, "https://www.youtube.com/@dustupstexas/live"));
        Assert.Equal(
            VideoId,
            LiveChatPolicy.ResolveChatVideoId(false, false, null, "https://www.youtube.com/watch?v=" + VideoId));
        Assert.Null(LiveChatPolicy.ResolveChatVideoId(true, false, VideoId, "https://www.youtube.com/watch?v=" + VideoId));
        Assert.Null(LiveChatPolicy.ResolveChatVideoId(false, true, VideoId, null));
        Assert.Null(LiveChatPolicy.ResolveChatVideoId(false, false, null, "https://www.youtube.com/@dustupstexas/live"));
    }

    [Fact]
    public void ChatProfile_IsSeparateFromTheWallpaperFolder()
    {
        Assert.Equal("WebView2Chat", LiveChatPolicy.UserDataFolderName);
        Assert.NotEqual(WebViewProfile.FolderName, LiveChatPolicy.UserDataFolderName);
        Assert.EndsWith(LiveChatPolicy.UserDataFolderName, LiveChatPolicy.UserDataFolder(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            Path.DirectorySeparatorChar + WebViewProfile.FolderName + Path.DirectorySeparatorChar,
            LiveChatPolicy.UserDataFolder() + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Show live chat", LiveChatPolicy.MenuCaption);
    }

    [Fact]
    public void TrayMenu_ListsLiveChatOffByDefault()
    {
        using var tray = new TrayIconService();
        Assert.Contains(LiveChatPolicy.MenuCaption, tray.MainMenuCaptions());
        tray.UpdateLiveChat(false);
        Assert.Contains(LiveChatPolicy.MenuCaption, tray.MainMenuCaptions());
    }
}
