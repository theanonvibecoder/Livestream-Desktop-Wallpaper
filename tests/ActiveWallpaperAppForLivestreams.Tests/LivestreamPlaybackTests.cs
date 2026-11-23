using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

/// <summary>
/// Plays a real YouTube embed in an off-screen WebView2, using the same shell and browser arguments as the app.
/// Prefers the Explore nature channel's current broadcast, which /embed/live_stream does not play.
/// </summary>
public class LivestreamPlaybackTests
{
    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int SwShowNa = 8;

    [Fact]
    public async Task HeadlessWebView_LoadsDefaultLiveEmbedAndStartsVideo()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => RunSta(done))
        {
            IsBackground = true,
            Name = "livestream-webview"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        await done.Task.WaitAsync(timeout.Token);
    }

    private static void RunSta(TaskCompletionSource done)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        _ = dispatcher.InvokeAsync(async () =>
        {
            try
            {
                await LoadDefaultLiveAsync();
                done.TrySetResult();
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
            finally
            {
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
            }
        });
        Dispatcher.Run();
    }

    private static async Task LoadDefaultLiveAsync()
    {
        var catalog = new StreamCatalogService();
        var stream = catalog.GetDefaultStream();
        Assert.NotNull(stream);
        Assert.True(
            YouTubeUrlHelper.TryResolve(
                stream!.Url,
                muted: true,
                stream.ChannelId,
                out var target,
                out var error,
                paused: false),
            error);
        Assert.True(target.IsOfficialEmbed, target.Url);

        var hwnd = CreateWindowEx(
            WsExToolWindow | WsExNoActivate,
            "Static",
            "ActiveWallpaper livestream test",
            WsPopup,
            -32000,
            -32000,
            1280,
            720,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero, hwnd);
        ShowWindow(hwnd, SwShowNa);

        var folder = Path.Combine(Path.GetTempPath(), "aw-live-test-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(folder);
        CoreWebView2Controller? controller = null;
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: folder,
                options: WallpaperHost.CreateWebViewEnvironmentOptions());
            controller = await environment.CreateCoreWebView2ControllerAsync(hwnd);
            controller.Bounds = new System.Drawing.Rectangle(0, 0, 1280, 720);
            controller.IsVisible = true;
            controller.DefaultBackgroundColor = System.Drawing.Color.Black;

            var core = controller.CoreWebView2;
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.IsMuted = true;
            WallpaperHost.InstallPlayerShell(core);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(WallpaperHost.BuildPlayerKeepAliveScript());
            var frames = new List<CoreWebView2Frame>();
            void OnFrame(object? sender, CoreWebView2FrameCreatedEventArgs e)
            {
                lock (frames)
                {
                    frames.Add(e.Frame);
                }
            }

            core.FrameCreated += OnFrame;
            core.FrameNavigationStarting += WallpaperHost.OnFrameNavigationStarting;

            // Channel live_stream embeds stay unavailable while a broadcast is up. Prefer that broadcast.
            var liveId = await YouTubeUrlHelper.TryGetActiveLiveVideoIdAsync("UC8NnosPOvXnm0O1u5YnLQiw");
            var source = liveId is null
                ? "https://www.youtube.com/watch?v=deRE0lmDDu4"
                : "https://www.youtube.com/watch?v=" + liveId;
            Assert.True(
                YouTubeUrlHelper.TryResolve(source, muted: true, channelIdHint: null, out target, out error, paused: false),
                error);
            Assert.True(YouTubeUrlHelper.ShouldUsePlayerShell(target.Url), target.Url);

            var navigated = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e) =>
                navigated.TrySetResult(e);
            core.NavigationCompleted += OnCompleted;
            core.Navigate(YouTubeUrlHelper.PlayerShellNavigationUrl(target.Url));

            CoreWebView2NavigationCompletedEventArgs completed;
            using (var navigationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(40)))
            {
                completed = await navigated.Task.WaitAsync(navigationTimeout.Token);
            }

            core.NavigationCompleted -= OnCompleted;
            Assert.True(
                completed.IsSuccess,
                $"Navigation failed: {completed.WebErrorStatus} url={core.Source}");
            Assert.Contains("wallpaper.invalid", core.Source, StringComparison.OrdinalIgnoreCase);

            var probe = await WaitForFramePlaybackAsync(frames, TimeSpan.FromSeconds(25));
            core.FrameCreated -= OnFrame;
            core.FrameNavigationStarting -= WallpaperHost.OnFrameNavigationStarting;
            Assert.DoesNotContain("Error 153", probe.Text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("configuration error", probe.Text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("This video is unavailable", probe.Text, StringComparison.OrdinalIgnoreCase);
            Assert.True(
                probe.ReadyState >= 2 || probe.CurrentTime > 0 || probe.VideoWidth > 0,
                $"YouTube embed did not start playback. source={source} title={probe.Title} href={probe.Href} text={probe.Text} media={probe}");
            Assert.True(core.IsMuted);

            // The shell cannot see the player. The frame script has to hold pause, then let playback resume.
            var hold = await core.ExecuteScriptAsync(WallpaperHost.BuildPlayerStateScript(muted: true, paused: true));
            Assert.DoesNotContain("error:", hold, StringComparison.OrdinalIgnoreCase);
            var held = await WaitForFrameConditionAsync(
                frames,
                TimeSpan.FromSeconds(6),
                probe => probe.Videos > 0 && probe.Paused);
            Assert.True(held.Paused, $"Frame script did not pause the embed. {held}");
            await Task.Delay(900);
            var stillHeld = await RunInFramesAsync(frames, FrameVideoScript);
            Assert.True(stillHeld?.Paused == true, $"Pause did not hold. {stillHeld}");

            var release = await core.ExecuteScriptAsync(WallpaperHost.BuildPlayerStateScript(muted: true, paused: false));
            Assert.DoesNotContain("error:", release, StringComparison.OrdinalIgnoreCase);
            var resumed = await WaitForFrameConditionAsync(
                frames,
                TimeSpan.FromSeconds(6),
                probe => probe.Videos > 0 && probe.Paused == false);
            Assert.True(
                resumed.Videos > 0 && resumed.Paused == false,
                $"Frame script left the video paused. {resumed}");
        }
        finally
        {
            try
            {
                controller?.Close();
            }
            catch
            {
                // The controller may already be gone.
            }

            DestroyWindow(hwnd);
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch
            {
                // WebView2 can keep the profile folder locked briefly after close.
            }
        }
    }

    private const string FrameVideoScript =
        """
        (function(){
          var el = document.querySelector('video');
          if (!el) return { videos: 0, paused: true, readyState: 0, currentTime: 0, videoWidth: 0, player: false, title: '', href: '', text: '', referrer: '' };
          return {
            videos: 1,
            paused: !!el.paused,
            readyState: el.readyState,
            currentTime: Number.isFinite(el.currentTime) ? el.currentTime : 0,
            videoWidth: el.videoWidth,
            player: true,
            title: document.title || '',
            href: location.href || '',
            text: '',
            referrer: document.referrer || ''
          };
        })()
        """;

    private static async Task<PlayerProbe?> RunInFramesAsync(List<CoreWebView2Frame> frames, string script)
    {
        CoreWebView2Frame[] snapshot;
        lock (frames)
        {
            snapshot = frames.ToArray();
        }

        PlayerProbe? best = null;
        foreach (var frame in snapshot)
        {
            try
            {
                var raw = await frame.ExecuteScriptAsync(script);
                var probe = JsonSerializer.Deserialize<PlayerProbe>(raw, JsonOptions);
                if (probe is null || probe.Videos == 0)
                {
                    continue;
                }

                if (probe.Paused)
                {
                    return probe;
                }

                best = probe;
            }
            catch (Exception ex) when (ex is InvalidOperationException or COMException or ArgumentException)
            {
                // The frame can be replaced while the script is running.
            }
        }

        return best;
    }

    private static async Task<PlayerProbe> WaitForFrameConditionAsync(
        List<CoreWebView2Frame> frames,
        TimeSpan budget,
        Func<PlayerProbe, bool> match)
    {
        var deadline = DateTime.UtcNow + budget;
        PlayerProbe last = new();
        while (DateTime.UtcNow < deadline)
        {
            var probe = await RunInFramesAsync(frames, FrameVideoScript);
            if (probe is not null)
            {
                last = probe;
                if (match(probe))
                {
                    return probe;
                }
            }

            await Task.Delay(400);
        }

        return last;
    }

    private static async Task<PlayerProbe> WaitForFramePlaybackAsync(List<CoreWebView2Frame> frames, TimeSpan budget)
    {
        const string script =
            """
            (function(){
              var videos = Array.prototype.slice.call(document.querySelectorAll('video'));
              var best = null;
              videos.forEach(function(el){
                if (!best || el.readyState > best.readyState || el.videoWidth > best.videoWidth) best = el;
              });
              var player = document.getElementById('movie_player') || document.querySelector('.html5-video-player, #player');
              var text = document.body ? (document.body.innerText || '').slice(0, 240) : '';
              return {
                videos: videos.length,
                player: !!player,
                title: document.title || '',
                href: location.href || '',
                text: text,
                referrer: document.referrer || '',
                readyState: best ? best.readyState : 0,
                currentTime: best && Number.isFinite(best.currentTime) ? best.currentTime : 0,
                videoWidth: best ? best.videoWidth : 0,
                paused: best ? !!best.paused : true
              };
            })()
            """;

        var deadline = DateTime.UtcNow + budget;
        PlayerProbe last = new() { Text = "no YouTube frame" };
        while (DateTime.UtcNow < deadline)
        {
            CoreWebView2Frame[] snapshot;
            lock (frames)
            {
                snapshot = frames.ToArray();
            }

            foreach (var frame in snapshot)
            {
                string raw;
                try
                {
                    raw = await frame.ExecuteScriptAsync(script);
                }
                catch (Exception ex) when (ex is InvalidOperationException or COMException or ArgumentException)
                {
                    continue;
                }

                var probe = JsonSerializer.Deserialize<PlayerProbe>(raw, JsonOptions);
                if (probe is null)
                {
                    continue;
                }

                last = probe;
                if (!probe.Text.Contains("Error 153", StringComparison.OrdinalIgnoreCase)
                    && !probe.Text.Contains("configuration error", StringComparison.OrdinalIgnoreCase)
                    && (probe.ReadyState >= 2 || probe.CurrentTime > 0 || probe.VideoWidth > 0))
                {
                    return probe;
                }
            }

            await Task.Delay(500);
        }

        return last;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class PlayerProbe
    {
        public int Videos { get; set; }
        public bool Player { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Href { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string Referrer { get; set; } = string.Empty;
        public int ReadyState { get; set; }
        public double CurrentTime { get; set; }
        public int VideoWidth { get; set; }
        public bool Paused { get; set; }

        public override string ToString() =>
            $"videos={Videos} player={Player} ready={ReadyState} t={CurrentTime:0.###} w={VideoWidth} paused={Paused} referrer={Referrer}";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(
        int dwExStyle,
        string lpClassName,
        string lpWindowName,
        int dwStyle,
        int x,
        int y,
        int nWidth,
        int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hWnd);
}
