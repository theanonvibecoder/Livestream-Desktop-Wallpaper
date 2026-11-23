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
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessExited, true)]
    [InlineData(CoreWebView2ProcessFailedKind.FrameRenderProcessExited, true)]
    [InlineData(CoreWebView2ProcessFailedKind.GpuProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.UtilityProcessExited, false)]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessUnresponsive, false)]
    public void ShouldRecreateAfterProcessFailure_OnlyFatalKinds(
        CoreWebView2ProcessFailedKind kind,
        bool expected)
    {
        Assert.Equal(expected, WallpaperHost.ShouldRecreateAfterProcessFailure(kind));
    }
}
