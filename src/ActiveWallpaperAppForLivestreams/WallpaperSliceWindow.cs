using System.Windows;
using System.Windows.Controls;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ActiveWallpaperAppForLivestreams;

/// <summary>
/// One selected screen, drawn at that screen's own scale.
/// The spanning picture is shifted so this window shows that screen's slice.
/// </summary>
internal sealed class WallpaperSliceWindow : Window
{
    private readonly WebView2 _view = new();
    private readonly Canvas _canvas = new();
    private readonly string _folder;
    private bool _ready;
    private bool _closed;
    private string? _shownDestination;
    private bool _suspended;
    private System.Windows.Controls.Image? _heldPicture;
    private bool _holdingPicture;
    private bool _stateApplied;
    private bool _lastPaused;
    private int _lastBrightness = int.MinValue;

    internal WallpaperSliceWindow(string deviceName)
    {
        _folder = WallpaperScreenLayout.SliceUserDataFolder(deviceName);
        Title = AppVersion.ProductName;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = false;
        Background = System.Windows.Media.Brushes.Black;
        Focusable = false;
        IsTabStop = false;
        ClipToBounds = true;
        _canvas.ClipToBounds = true;
        _view.DefaultBackgroundColor = System.Drawing.Color.Black;
        _view.Focusable = false;
        System.IO.Directory.CreateDirectory(_folder);
        _view.CreationProperties = new CoreWebView2CreationProperties
        {
            UserDataFolder = _folder,
            AdditionalBrowserArguments = WallpaperHost.CreateWebViewEnvironmentOptions().AdditionalBrowserArguments
        };
        _canvas.Children.Add(_view);
        Content = _canvas;
    }

    internal void ApplySlice(WallpaperScreenLayout.SliceLayout slice, double screenWidthDips, double screenHeightDips)
    {
        _canvas.Width = screenWidthDips;
        _canvas.Height = screenHeightDips;
        _view.Width = slice.ViewWidth;
        _view.Height = slice.ViewHeight;
        Canvas.SetLeft(_view, slice.OffsetX);
        Canvas.SetTop(_view, slice.OffsetY);
        _view.RenderTransformOrigin = new System.Windows.Point(0, 0);
        _view.RenderTransform = new System.Windows.Media.ScaleTransform(slice.LetterboxScale, slice.LetterboxScale);
        if (slice.LetterboxScale > 0 && Math.Abs(slice.LetterboxScale - 1) > 0.001)
        {
            Canvas.SetLeft(_view, slice.LetterboxLeft + slice.OffsetX * slice.LetterboxScale);
            Canvas.SetTop(_view, slice.LetterboxTop + slice.OffsetY * slice.LetterboxScale);
        }
    }

    internal async Task ShowDestinationAsync(string? destination, bool paused, int brightness)
    {
        if (_closed || string.IsNullOrWhiteSpace(destination))
        {
            return;
        }

        if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(destination))
        {
            return;
        }

        try
        {
            await EnsureAsync();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Screen slice WebView2 failed to start: " + ex.Message);
            return;
        }

        if (_closed || _view.CoreWebView2 is null)
        {
            return;
        }

        if (!string.Equals(_shownDestination, destination, StringComparison.Ordinal))
        {
            if (YouTubeUrlHelper.ShellShowsLoading(destination))
            {
                await HoldLastPictureAsync();
            }
            else
            {
                ReleaseHeldPicture();
            }

            _shownDestination = destination;
            _stateApplied = false;
            _view.CoreWebView2.Navigate(destination);
            if (YouTubeUrlHelper.ShellShowsLoading(destination))
            {
                _ = ReleaseSliceHoldWhenReadyAsync(destination);
            }
        }

        await ApplyStateAsync(paused, brightness);
    }

    internal async Task ApplyStateAsync(bool paused, int brightness)
    {
        if (_closed || !_ready || _view.CoreWebView2 is null || _suspended)
        {
            return;
        }

        if (_stateApplied && _lastPaused == paused && _lastBrightness == brightness)
        {
            return;
        }

        try
        {
            _view.CoreWebView2.IsMuted = true;
            await _view.CoreWebView2.ExecuteScriptAsync(
                WallpaperHost.BuildPlayerStateScript(muted: true, paused, volume: 0, brightness));
            _stateApplied = true;
            _lastPaused = paused;
            _lastBrightness = brightness;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Screen slice state skipped: " + ex.Message);
        }
    }

    internal async Task SeekTowardAsync(double seconds, bool paused)
    {
        if (_closed || !_ready || _view.CoreWebView2 is null || _suspended || seconds < 0 || double.IsNaN(seconds))
        {
            return;
        }

        var text = seconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var script =
            "(function(){var t=" + text + ";document.querySelectorAll('video').forEach(function(el){try{if(Math.abs((el.currentTime||0)-t)>1.5){el.currentTime=t;}"
            + (paused ? "el.pause();" : "")
            + "}catch(e){}});})();";
        try
        {
            await _view.CoreWebView2.ExecuteScriptAsync(script);
        }
        catch (Exception ex)
        {
            AppLog.Warn("Screen slice seek skipped: " + ex.Message);
        }
    }

    internal async Task SetSuspendedAsync(bool suspended)
    {
        if (_closed || !_ready || _view.CoreWebView2 is null || _suspended == suspended)
        {
            return;
        }

        try
        {
            if (suspended)
            {
                _view.Visibility = Visibility.Collapsed;
                await _view.CoreWebView2.TrySuspendAsync();
                _suspended = true;
            }
            else
            {
                _view.Visibility = Visibility.Visible;
                _view.CoreWebView2.Resume();
                _suspended = false;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Screen slice suspend skipped: " + ex.Message);
        }
    }

    private async Task HoldLastPictureAsync()
    {
        if (_closed || _holdingPicture || _suspended || _view.CoreWebView2 is null || !IsVisible)
        {
            return;
        }

        try
        {
            using var stream = new System.IO.MemoryStream();
            await _view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            if (!HeldPicture.CanHold(stream.Length))
            {
                return;
            }

            stream.Position = 0;
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            _heldPicture ??= new System.Windows.Controls.Image
            {
                Stretch = System.Windows.Media.Stretch.Fill,
                IsHitTestVisible = false
            };
            _heldPicture.Source = image;
            _heldPicture.Width = _canvas.Width;
            _heldPicture.Height = _canvas.Height;
            if (!_canvas.Children.Contains(_heldPicture))
            {
                _canvas.Children.Add(_heldPicture);
            }

            _holdingPicture = true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Screen slice picture could not be held: " + ex.Message);
        }
    }

    private void ReleaseHeldPicture()
    {
        if (_heldPicture is not null)
        {
            _heldPicture.Source = null;
            _canvas.Children.Remove(_heldPicture);
        }

        _holdingPicture = false;
    }

    private async Task ReleaseSliceHoldWhenReadyAsync(string destination)
    {
        for (var attempt = 0; attempt < 40 && !_closed; attempt++)
        {
            try
            {
                await Task.Delay(500);
            }
            catch (Exception)
            {
                break;
            }

            if (_closed || _view.CoreWebView2 is null)
            {
                break;
            }

            if (!string.Equals(_shownDestination, destination, StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                var result = await _view.CoreWebView2.ExecuteScriptAsync(
                    "(function(){var el=document.querySelector('video');return !!(el&&el.videoWidth>0&&el.readyState>=2);})()");
                if (string.Equals(result, "true", StringComparison.Ordinal))
                {
                    ReleaseHeldPicture();
                    return;
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Screen slice picture check skipped: " + ex.Message);
            }
        }

        if (string.Equals(_shownDestination, destination, StringComparison.Ordinal))
        {
            ReleaseHeldPicture();
        }
    }

    internal void CloseSlice()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        try
        {
            _view.Dispose();
        }
        catch
        {
            // The control may already be gone.
        }

        Close();
    }

    private async Task EnsureAsync()
    {
        if (_ready)
        {
            return;
        }

        var environment = await CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: _folder,
            options: WallpaperHost.CreateWebViewEnvironmentOptions());
        await _view.EnsureCoreWebView2Async(environment);
        var core = _view.CoreWebView2;
        if (core is null || _closed)
        {
            return;
        }

        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.NavigationStarting += (_, e) =>
        {
            if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(e.Uri))
            {
                e.Cancel = true;
            }
        };
        core.FrameNavigationStarting += (_, e) =>
        {
            if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(e.Uri, childFrame: true))
            {
                e.Cancel = true;
            }
        };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) =>
        {
            e.Cancel = true;
            e.Handled = true;
        };
        core.IsMuted = true;
        _ready = true;
    }
}
