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
        Assert.Equal("https://www.youtube.com/live_chat?v=dQw4w9WgXcQ&is_popout=1&theme=dark", live);
        Assert.Equal("https://www.youtube.com/live_chat_replay?v=dQw4w9WgXcQ&is_popout=1&theme=dark", replay);
        Assert.Contains("theme=dark", live, StringComparison.Ordinal);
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
        Assert.Equal("Hide live chat", LiveChatPolicy.MenuCaptionFor(true));
        Assert.Equal("Show live chat", LiveChatPolicy.MenuCaptionFor(false));
        Assert.Equal("Live chat could not load.", LiveChatPolicy.ChatLoadFailedStatus);
    }

    [Fact]
    public void TrayMenu_ListsLiveChatOffByDefault()
    {
        using var tray = new TrayIconService();
        Assert.Contains(LiveChatPolicy.MenuCaption, tray.MainMenuCaptions());
        tray.UpdateLiveChat(false);
        Assert.Contains(LiveChatPolicy.MenuCaption, tray.MainMenuCaptions());
        tray.UpdateLiveChat(true);
        Assert.Contains(LiveChatPolicy.HideMenuCaption, tray.MainMenuCaptions());
        Assert.DoesNotContain(LiveChatPolicy.MenuCaption, tray.MainMenuCaptions());
        tray.UpdateLiveChat(false);
        Assert.Contains(LiveChatPolicy.MenuCaption, tray.MainMenuCaptions());
        Assert.DoesNotContain(LiveChatPolicy.HideMenuCaption, tray.MainMenuCaptions());
        Assert.Contains(DonationLinks.UnexpectedHostOverrideCaption, tray.MainMenuCaptions());

        var closed = tray.LiveChatMenuAppearance();
        Assert.Equal(LiveChatPolicy.MenuCaption, closed.Text);
        Assert.True(closed.Bold);
        Assert.True(closed.Underline);
        Assert.False(closed.NeighborBold);
        tray.UpdateLiveChat(true);
        var open = tray.LiveChatMenuAppearance();
        Assert.Equal(LiveChatPolicy.HideMenuCaption, open.Text);
        Assert.True(open.Bold);
        Assert.True(open.Underline);
        Assert.Equal(closed.ForeColor, open.ForeColor);
        tray.UpdateLiveChat(false);
    }

    [Fact]
    public void ChatCreationProperties_UseTheChatFolderAndProfile()
    {
        var properties = LiveChatPolicy.CreateChatCreationProperties();
        Assert.Equal(LiveChatPolicy.UserDataFolder(), properties.UserDataFolder);
        Assert.Equal(LiveChatPolicy.ProfileName, properties.ProfileName);
        Assert.False(properties.IsInPrivateModeEnabled);
        Assert.EndsWith(LiveChatPolicy.UserDataFolderName, properties.UserDataFolder, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ChatLoad_IgnoresARequestThatIsNoLongerCurrent()
    {
        Assert.True(LiveChatPolicy.IsCurrentChatRequest(3, 3));
        Assert.False(LiveChatPolicy.IsCurrentChatRequest(2, 3));
    }

    [Fact]
    public void ChatLoad_RemembersTheUrlOnlyAfterASuccessfulAllowedLoad()
    {
        Assert.True(LiveChatPolicy.ShouldRememberShownUrl(true, "https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.False(LiveChatPolicy.ShouldRememberShownUrl(false, "https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.False(LiveChatPolicy.ShouldRememberShownUrl(true, "about:blank"));
        Assert.False(LiveChatPolicy.ShouldRememberShownUrl(true, null));
        Assert.True(LiveChatPolicy.ShouldSkipChatNavigation(
            "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1",
            "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1"));
        Assert.False(LiveChatPolicy.ShouldSkipChatNavigation(null, "https://www.youtube.com/live_chat?v=" + VideoId));
    }

    [Fact]
    public void ChatLoad_BlanksOnlyACompletedOffListNavigation()
    {
        Assert.True(LiveChatPolicy.ShouldBlankAfterNavigation(true, "https://www.youtube.com/watch?v=" + VideoId));
        Assert.False(LiveChatPolicy.ShouldBlankAfterNavigation(false, "https://www.youtube.com/watch?v=" + VideoId));
        Assert.False(LiveChatPolicy.ShouldBlankAfterNavigation(true, null));
        Assert.False(LiveChatPolicy.ShouldBlankAfterNavigation(true, ""));
        Assert.False(LiveChatPolicy.ShouldBlankAfterNavigation(false, null));
        Assert.False(LiveChatPolicy.ShouldBlankAfterNavigation(true, "https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.False(LiveChatPolicy.ShouldBlankAfterNavigation(true, "about:blank"));
        Assert.False(LiveChatPolicy.ShouldBlankAfterNavigation(
            true,
            "https://accounts.google.com/v3/signin/identifier?continue=https://www.youtube.com/signin"));
        Assert.False(LiveChatPolicy.ShouldBlankAfterNavigation(true, "https://www.youtube.com/signin?action_handle_signin=true"));
    }

    [Fact]
    public void ChatSignIn_OpensTheGoogleSignInPageAndTheYouTubeReturn()
    {
        Assert.True(LiveChatPolicy.IsAllowedSignInNavigation(
            "https://accounts.google.com/ServiceLogin?service=youtube&continue=https://www.youtube.com/signin"));
        Assert.True(LiveChatPolicy.IsAllowedChatDocumentNavigation(
            "https://accounts.google.com/v3/signin/identifier?service=youtube"));
        Assert.True(LiveChatPolicy.IsAllowedSignInNavigation("https://accounts.youtube.com/accounts/CheckConnection"));
        Assert.True(LiveChatPolicy.IsAllowedSignInNavigation("https://consent.google.com/"));
        Assert.True(LiveChatPolicy.IsAllowedSignInNavigation("https://www.youtube.com/signin?action_handle_signin=true"));
        Assert.True(LiveChatPolicy.IsAllowedSignInFrame("https://accounts.youtube.com/accounts/CheckConnection"));
        Assert.True(LiveChatPolicy.IsAllowedSignInFrame("about:blank"));
        Assert.True(LiveChatPolicy.IsAllowedChatDocumentNavigation("https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.False(LiveChatPolicy.IsAllowedNavigation("https://accounts.google.com/ServiceLogin?service=youtube"));
        Assert.False(LiveChatPolicy.IsAllowedFrameNavigation("https://accounts.google.com/"));
        Assert.False(LiveChatPolicy.IsAllowedSignInNavigation("https://www.youtube.com/watch?v=" + VideoId));
        Assert.False(LiveChatPolicy.IsAllowedSignInNavigation("https://www.youtube.com/embed/" + VideoId));
        Assert.False(LiveChatPolicy.IsAllowedSignInNavigation("http://accounts.google.com/ServiceLogin"));
        Assert.False(LiveChatPolicy.IsAllowedSignInNavigation("https://evil.example/ServiceLogin"));
        Assert.False(LiveChatPolicy.IsAllowedSignInNavigation("https://accounts.google.com:444/ServiceLogin"));
        Assert.False(LiveChatPolicy.IsAllowedChatDocumentNavigation("https://www.youtube.com/watch?v=" + VideoId));
    }

    [Fact]
    public void ChatSignIn_ReturnsToChatWhenTheSignInPageAsksToClose()
    {
        var chat = "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1";
        Assert.True(LiveChatPolicy.ShouldReturnToChatAfterWindowClose(
            "https://accounts.google.com/v3/signin/speedbump/passkeyenrollment",
            chat));
        Assert.True(LiveChatPolicy.ShouldReturnToChatAfterWindowClose(
            "https://www.youtube.com/signin?action_handle_signin=true",
            chat));
        Assert.False(LiveChatPolicy.ShouldReturnToChatAfterWindowClose(chat, chat));
        Assert.False(LiveChatPolicy.ShouldReturnToChatAfterWindowClose(
            "https://accounts.google.com/v3/signin/identifier",
            "https://www.youtube.com/watch?v=" + VideoId));
        Assert.False(LiveChatPolicy.ShouldReturnToChatAfterWindowClose(
            "https://accounts.google.com/v3/signin/identifier",
            "about:blank"));
        Assert.Equal(chat, LiveChatPolicy.ChatUrlAfterSignInClose(chat, "https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.Equal(
            "https://www.youtube.com/live_chat?v=" + VideoId,
            LiveChatPolicy.ChatUrlAfterSignInClose(null, "https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.Null(LiveChatPolicy.ChatUrlAfterSignInClose("about:blank", "https://www.youtube.com/watch?v=" + VideoId));
    }

    [Fact]
    public void ChatSignIn_ReturnsToChatWhenSignInContinuesToTheAccountPage()
    {
        var chat = "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1&theme=dark";
        Assert.True(LiveChatPolicy.IsSignInCompletionNavigation("https://myaccount.google.com/"));
        Assert.True(LiveChatPolicy.IsSignInCompletionNavigation("https://myaccount.google.com/intro/passkey"));
        Assert.False(LiveChatPolicy.IsSignInCompletionNavigation("https://accounts.google.com/v3/signin/identifier"));
        Assert.False(LiveChatPolicy.IsSignInCompletionNavigation("https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.False(LiveChatPolicy.IsSignInCompletionNavigation("http://myaccount.google.com/"));
        Assert.False(LiveChatPolicy.IsAllowedChatDocumentNavigation("https://myaccount.google.com/"));
        Assert.True(LiveChatPolicy.ShouldReturnToChatAfterSignInCompletion(
            "https://accounts.google.com/v3/signin/speedbump/passkeyenrollment",
            "https://myaccount.google.com/",
            chat));
        Assert.True(LiveChatPolicy.ShouldReturnToChatAfterSignInCompletion(
            "https://www.youtube.com/signin?action_handle_signin=true",
            "https://myaccount.google.com/",
            chat));
        Assert.False(LiveChatPolicy.ShouldReturnToChatAfterSignInCompletion(
            "https://accounts.google.com/v3/signin/identifier",
            "https://accounts.google.com/v3/signin/challenge/pwd",
            chat));
        Assert.False(LiveChatPolicy.ShouldReturnToChatAfterSignInCompletion(
            chat,
            "https://myaccount.google.com/",
            chat));
        Assert.False(LiveChatPolicy.ShouldReturnToChatAfterSignInCompletion(
            "https://accounts.google.com/v3/signin/identifier",
            "https://myaccount.google.com/",
            "https://www.youtube.com/watch?v=" + VideoId));
    }

    [Fact]
    public void ChatSignIn_FinishesTheYouTubeSessionAfterGoogleSignIn()
    {
        var chat = "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1&theme=dark";
        var signIn = "https://accounts.google.com/v3/signin/speedbump/changepassword/changepasswordnudge"
            + "?continue=" + Uri.EscapeDataString("https://www.youtube.com/signin?action_handle_signin=true&next=" + Uri.EscapeDataString(chat))
            + "&service=youtube";
        var continued = LiveChatPolicy.YouTubeSignInContinueUrl(signIn);
        Assert.Equal(
            "https://www.youtube.com/signin?action_handle_signin=true&next=" + Uri.EscapeDataString(chat),
            continued);
        Assert.Null(LiveChatPolicy.YouTubeSignInContinueUrl(
            "https://accounts.google.com/v3/signin/identifier?continue=" + Uri.EscapeDataString("https://myaccount.google.com/")));
        Assert.Null(LiveChatPolicy.YouTubeSignInContinueUrl(chat));

        var handoff = LiveChatPolicy.YouTubeSignInHandoffUrl(continued, chat);
        Assert.NotNull(handoff);
        Assert.StartsWith("https://accounts.google.com/ServiceLogin?service=youtube&passive=true&continue=", handoff, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString(continued!), handoff, StringComparison.Ordinal);
        Assert.True(LiveChatPolicy.IsAllowedSignInNavigation(handoff));
        Assert.False(LiveChatPolicy.IsAllowedNavigation(handoff));

        var built = LiveChatPolicy.YouTubeSignInHandoffUrl(null, chat);
        Assert.NotNull(built);
        Assert.Contains(Uri.EscapeDataString("https://www.youtube.com/signin?action_handle_signin=true&next="), built, StringComparison.Ordinal);
        Assert.Null(LiveChatPolicy.YouTubeSignInHandoffUrl(null, "https://www.youtube.com/watch?v=" + VideoId));
        Assert.Null(LiveChatPolicy.YouTubeSignInHandoffUrl("https://myaccount.google.com/", "about:blank"));

        Assert.True(LiveChatPolicy.ShouldFinishYouTubeSignIn(
            "https://accounts.google.com/v3/signin/speedbump/changepassword/changepasswordnudge",
            "https://myaccount.google.com/",
            chat,
            handoffAlreadyStarted: false));
        Assert.False(LiveChatPolicy.ShouldFinishYouTubeSignIn(
            "https://accounts.google.com/v3/signin/speedbump/changepassword/changepasswordnudge",
            "https://myaccount.google.com/",
            chat,
            handoffAlreadyStarted: true));
        Assert.False(LiveChatPolicy.ShouldFinishYouTubeSignIn(
            chat,
            "https://myaccount.google.com/",
            chat,
            handoffAlreadyStarted: false));

        var signInReturn = LiveChatPolicy.YouTubeSignInReturnUrl(continued, chat);
        Assert.Equal(continued, signInReturn);
        Assert.True(LiveChatPolicy.IsAllowedSignInNavigation(signInReturn));
        Assert.True(LiveChatPolicy.ShouldOpenYouTubeSignInReturn(
            "https://accounts.google.com/ServiceLogin?service=youtube",
            "https://myaccount.google.com/",
            chat,
            handoffStep: 1));
        Assert.False(LiveChatPolicy.ShouldOpenYouTubeSignInReturn(
            "https://accounts.google.com/ServiceLogin?service=youtube",
            "https://myaccount.google.com/",
            chat,
            handoffStep: 0));
        Assert.False(LiveChatPolicy.ShouldOpenYouTubeSignInReturn(
            "https://accounts.google.com/ServiceLogin?service=youtube",
            "https://myaccount.google.com/",
            chat,
            handoffStep: 2));
    }

    [Fact]
    public void ChatSignIn_ReloadsChatAfterSignInReturnsToTheChatPage()
    {
        var chat = "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1&theme=dark";
        Assert.True(LiveChatPolicy.SignInIsReturningToChat(
            "https://www.youtube.com/signin?action_handle_signin=true",
            chat));
        Assert.True(LiveChatPolicy.SignInIsReturningToChat(
            "https://accounts.google.com/ServiceLogin?continue=" + chat,
            chat));
        Assert.False(LiveChatPolicy.SignInIsReturningToChat(chat, chat));
        Assert.False(LiveChatPolicy.SignInIsReturningToChat(
            "https://accounts.google.com/v3/signin/identifier",
            "https://accounts.google.com/v3/signin/challenge/pwd"));
        Assert.True(LiveChatPolicy.ShouldReloadChatAfterSignInReturn(true, chat));
        Assert.False(LiveChatPolicy.ShouldReloadChatAfterSignInReturn(false, chat));
        Assert.False(LiveChatPolicy.ShouldReloadChatAfterSignInReturn(true, "about:blank"));
        Assert.False(LiveChatPolicy.ShouldReloadChatAfterSignInReturn(
            true,
            "https://accounts.google.com/v3/signin/identifier"));
    }

    [Fact]
    public void ChatLookup_AsksForTheChannelWhenTheVideoIdIsUnknown()
    {
        Assert.Equal(
            "UCabcdefghijklmnopqrstuv",
            LiveChatPolicy.ChannelIdForChatLookup(
                false,
                false,
                null,
                "UCabcdefghijklmnopqrstuv",
                "https://www.youtube.com/@dustupstexas/live",
                null,
                muted: true,
                paused: false));
        Assert.Null(LiveChatPolicy.ChannelIdForChatLookup(
            false,
            false,
            VideoId,
            "UCabcdefghijklmnopqrstuv",
            "https://www.youtube.com/@dustupstexas/live",
            null,
            muted: true,
            paused: false));
        Assert.Null(LiveChatPolicy.ChannelIdForChatLookup(
            true,
            false,
            null,
            "UCabcdefghijklmnopqrstuv",
            null,
            null,
            muted: true,
            paused: false));
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/live_chat_frame?v=dQw4w9WgXcQ")]
    public void FrameNavigation_StaysLimitedToTheChatPaths(string uri)
    {
        Assert.False(LiveChatPolicy.IsAllowedNavigation(uri));
        Assert.True(LiveChatPolicy.IsAllowedNavigation("https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.True(LiveChatPolicy.IsAllowedNavigation("https://www.youtube.com/live_chat_replay?v=" + VideoId));
    }

    [Fact]
    public void ChatCompletion_RequiresTheCurrentNavigationId()
    {
        Assert.True(LiveChatPolicy.AcceptsChatCompletion(7, 7));
        Assert.False(LiveChatPolicy.AcceptsChatCompletion(7, 8));
        Assert.False(LiveChatPolicy.AcceptsChatCompletion(null, 7));
    }

    [Fact]
    public void ChatCompletion_RemembersARedirectedCurrentLoadAndIgnoresAnOlderLoad()
    {
        var pending = "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1";
        var redirected = "https://www.youtube.com/live_chat?v=" + VideoId;
        var started = new HashSet<ulong> { 4 };
        Assert.True(LiveChatPolicy.AcceptsCurrentChatCompletion(2, 2, 4, started, 4, pending, redirected));
        Assert.True(LiveChatPolicy.AcceptsCurrentChatCompletion(2, 2, 5, started, 4, pending, redirected));
        Assert.True(LiveChatPolicy.BelongsToPendingChatLoad(pending, redirected));
        Assert.False(LiveChatPolicy.AcceptsCurrentChatCompletion(2, 2, 3, started, 4, pending, redirected));
        Assert.False(LiveChatPolicy.AcceptsCurrentChatCompletion(1, 2, 4, started, 4, pending, redirected));
        Assert.False(LiveChatPolicy.AcceptsCurrentChatCompletion(
            2,
            2,
            5,
            started,
            4,
            pending,
            "https://www.youtube.com/live_chat?v=aaaaaaaaaaa"));
        Assert.False(LiveChatPolicy.BelongsToPendingChatLoad(
            pending,
            "https://www.youtube.com/live_chat?v=aaaaaaaaaaa"));
        Assert.False(LiveChatPolicy.AcceptsCurrentChatCompletion(2, 2, 5, started, 4, pending, "about:blank"));
    }

    [Fact]
    public void ChatLookup_DoesNotServeThePreviousBroadcastAfterAFailedLookup()
    {
        const string channel = "UCabcdefghijklmnopqrstuv";
        var playback = LiveChatPolicy.ChatPlaybackKey("dustups-texas", "https://www.youtube.com/@dustupstexas/live", channel);
        Assert.Null(LiveChatPolicy.ChatVideoAfterFailedLookup(channel, playback));
        Assert.Equal(
            VideoId,
            LiveChatPolicy.ChatVideoAfterFailedLookup(channel, playback, channel, VideoId, playback));
        Assert.Null(LiveChatPolicy.ChatVideoAfterFailedLookup(
            channel,
            playback,
            "UCotherchannelid000000",
            VideoId,
            playback));
        Assert.Null(LiveChatPolicy.ChatVideoAfterFailedLookup(
            channel,
            playback,
            channel,
            VideoId,
            playback + "-other"));
        Assert.Equal(VideoId, LiveChatPolicy.LastKnownChatVideoId(channel, channel, VideoId, playback, playback));
    }

    [Fact]
    public void ChatLookup_KeepsTheLastKnownVideoForTheSameChannel()
    {
        const string channel = "UCabcdefghijklmnopqrstuv";
        Assert.Equal(VideoId, LiveChatPolicy.LastKnownChatVideoId(channel, channel, VideoId));
        Assert.Null(LiveChatPolicy.LastKnownChatVideoId(channel, "UCotherchannelid000000", VideoId));
        Assert.Null(LiveChatPolicy.LastKnownChatVideoId(channel, channel, null));
        Assert.Null(LiveChatPolicy.LastKnownChatVideoId(null, channel, VideoId));
        Assert.Null(LiveChatPolicy.LastKnownChatVideoId(channel, channel, "live_stream"));
        var playback = LiveChatPolicy.ChatPlaybackKey("dustups-texas", "https://www.youtube.com/@dustupstexas/live", channel);
        Assert.Equal(
            VideoId,
            LiveChatPolicy.LastKnownChatVideoId(channel, channel, VideoId, playback, playback));
        Assert.Null(LiveChatPolicy.LastKnownChatVideoId(
            channel,
            channel,
            VideoId,
            playback,
            LiveChatPolicy.ChatPlaybackKey("wolf", "https://www.youtube.com/@intlwolfcenter/live", channel)));
        Assert.Equal("aaaaaaaaaaa", LiveChatPolicy.LastKnownChatVideoId(channel, channel, "aaaaaaaaaaa", playback, playback));
    }

    [Fact]
    public void ChatLookup_OpensTheRememberedLiveOrReplayPageForAKeptVideo()
    {
        Assert.True(LiveChatPolicy.ReplayForKeptChatVideo(kept: true, rememberedReplay: true, currentReplay: false));
        Assert.False(LiveChatPolicy.ReplayForKeptChatVideo(kept: true, rememberedReplay: false, currentReplay: true));
        Assert.True(LiveChatPolicy.ReplayForKeptChatVideo(kept: false, rememberedReplay: false, currentReplay: true));
        Assert.Contains("live_chat_replay", LiveChatPolicy.BuildChatUrl(VideoId, replay: true), StringComparison.Ordinal);
        Assert.Contains("/live_chat?", LiveChatPolicy.BuildChatUrl(VideoId, replay: false), StringComparison.Ordinal);
    }

    [Fact]
    public void ChatFrames_StayOnTheTwoChatPaths()
    {
        Assert.True(LiveChatPolicy.IsAllowedFrameNavigation("about:blank"));
        Assert.True(LiveChatPolicy.IsAllowedFrameNavigation("https://www.youtube.com/live_chat?v=" + VideoId));
        Assert.True(LiveChatPolicy.IsAllowedFrameNavigation("https://www.youtube.com/live_chat_replay?v=" + VideoId));
        Assert.True(LiveChatPolicy.IsAllowedFrameNavigation("https://www.youtube.com:443/live_chat?v=" + VideoId));
        Assert.True(LiveChatPolicy.IsAllowedFrameNavigation("https://www.youtube.com/live_chat/?v=" + VideoId));
        Assert.False(LiveChatPolicy.IsAllowedFrameNavigation("https://www.youtube.com/embed/" + VideoId));
        Assert.False(LiveChatPolicy.IsAllowedFrameNavigation("https://www.youtube.com/watch?v=" + VideoId));
        Assert.False(LiveChatPolicy.IsAllowedFrameNavigation("https://accounts.google.com/"));
        Assert.False(LiveChatPolicy.IsAllowedFrameNavigation("https://www.youtube.com/iframe_api"));
        Assert.False(LiveChatPolicy.IsAllowedFrameNavigation("https://www.youtube-nocookie.com/live_chat?v=" + VideoId));
    }

    [Fact]
    public void ChatLoad_SkipsAReloadWhenTheSameVideoIsAlreadyShowing()
    {
        Assert.True(LiveChatPolicy.ShouldSkipChatNavigation(
            "https://www.youtube.com/live_chat?v=" + VideoId,
            "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1"));
        Assert.False(LiveChatPolicy.ShouldSkipChatNavigation(
            "https://www.youtube.com/live_chat?v=" + VideoId,
            "https://www.youtube.com/live_chat?v=aaaaaaaaaaa&is_popout=1"));
        Assert.False(LiveChatPolicy.ShouldSkipChatNavigation(
            "https://www.youtube.com/live_chat?v=" + VideoId,
            "https://www.youtube.com/live_chat_replay?v=" + VideoId + "&is_popout=1"));
        Assert.True(LiveChatPolicy.ShouldSkipChatNavigation(
            "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1",
            "https://www.youtube.com/live_chat?v=" + VideoId + "&is_popout=1"));
    }

    [Fact]
    public void ChatLoad_DropsCompletedNavigationIds()
    {
        var started = new HashSet<ulong> { 4, 5, 6 };
        LiveChatPolicy.DropCompletedNavigationIds(started, 5);
        Assert.Contains(4UL, started);
        Assert.DoesNotContain(5UL, started);
        Assert.Contains(6UL, started);
    }

    [Fact]
    public void ChatLookup_WaitsBeforeRetryingAFailedChannelLookup()
    {
        var failedAt = new DateTimeOffset(2026, 12, 12, 22, 0, 0, TimeSpan.Zero);
        Assert.True(LiveChatPolicy.ShouldRetryChatLookup(null, failedAt));
        Assert.False(LiveChatPolicy.ShouldRetryChatLookup(failedAt, failedAt.AddSeconds(10)));
        Assert.True(LiveChatPolicy.ShouldRetryChatLookup(failedAt, failedAt + LiveChatPolicy.ChatLookupRetryDelay));
    }
}
