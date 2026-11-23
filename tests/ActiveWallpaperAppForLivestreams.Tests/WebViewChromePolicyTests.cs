using ActiveWallpaperAppForLivestreams;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class WebViewChromePolicyTests
{
    [Theory]
    [InlineData(CoreWebView2ScriptDialogKind.Alert, true)]
    [InlineData(CoreWebView2ScriptDialogKind.Beforeunload, true)]
    [InlineData(CoreWebView2ScriptDialogKind.Confirm, false)]
    [InlineData(CoreWebView2ScriptDialogKind.Prompt, false)]
    public void ShouldAcceptScriptDialog_OnlyUnblocksAlertAndNavigation(
        CoreWebView2ScriptDialogKind kind,
        bool expected)
    {
        Assert.Equal(expected, WallpaperHost.ShouldAcceptScriptDialog(kind));
    }
}
