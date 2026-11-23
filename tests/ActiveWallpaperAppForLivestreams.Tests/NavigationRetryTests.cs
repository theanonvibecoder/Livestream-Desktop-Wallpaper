using ActiveWallpaperAppForLivestreams;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class NavigationRetryTests
{
    [Theory]
    [InlineData(CoreWebView2WebErrorStatus.ConnectionAborted, false)]
    [InlineData(CoreWebView2WebErrorStatus.OperationCanceled, false)]
    [InlineData(CoreWebView2WebErrorStatus.HostNameNotResolved, true)]
    [InlineData(CoreWebView2WebErrorStatus.Timeout, true)]
    [InlineData(CoreWebView2WebErrorStatus.ConnectionReset, true)]
    public void ShouldRetryAfterNavigationError_SkipsBenignCancels(
        CoreWebView2WebErrorStatus status,
        bool expected)
    {
        Assert.Equal(expected, WallpaperHost.ShouldRetryAfterNavigationError(status));
    }

    [Theory]
    [InlineData(CoreWebView2ProcessFailedKind.BrowserProcessExited, true)]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.FrameRenderProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.GpuProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.UtilityProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessUnresponsive, false)]
    public void ShouldRecreateAfterProcessFailure_OnlyBrowserExit(
        CoreWebView2ProcessFailedKind kind,
        bool expected)
    {
        Assert.Equal(expected, WallpaperHost.ShouldRecreateAfterProcessFailure(kind));
    }

    [Theory]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessExited, true)]
    [InlineData(CoreWebView2ProcessFailedKind.FrameRenderProcessExited, true)]
    [InlineData(CoreWebView2ProcessFailedKind.BrowserProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.GpuProcessExited, false)]
    public void ShouldReloadAfterProcessFailure_RendererOnly(
        CoreWebView2ProcessFailedKind kind,
        bool expected)
    {
        Assert.Equal(expected, WallpaperHost.ShouldReloadAfterProcessFailure(kind));
    }

    [Fact]
    public void CreateWebViewEnvironmentOptions_KeepsWallpaperPlayingBehindDesktop()
    {
        var args = WallpaperHost.CreateWebViewEnvironmentOptions().AdditionalBrowserArguments;
        Assert.Contains("--autoplay-policy=no-user-gesture-required", args, StringComparison.Ordinal);
        Assert.Contains("--disable-features=CalculateNativeWinOcclusion", args, StringComparison.Ordinal);
    }
}
