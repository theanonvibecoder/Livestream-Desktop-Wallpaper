using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

/// <summary>
/// Loads the catalog's default livestream in a real WebView2, off-screen, with the app's browser arguments.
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

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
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
            await core.AddScriptToExecuteOnDocumentCreatedAsync(WallpaperHost.BuildPlayerKeepAliveScript());

            var navigated = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e) =>
                navigated.TrySetResult(e);
            core.NavigationCompleted += OnCompleted;
            core.Navigate(target.Url);

            CoreWebView2NavigationCompletedEventArgs completed;
            using (var navigationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(40)))
            {
                completed = await navigated.Task.WaitAsync(navigationTimeout.Token);
            }

            core.NavigationCompleted -= OnCompleted;
            Assert.True(
                completed.IsSuccess,
                $"Navigation failed: {completed.WebErrorStatus} url={core.Source}");
            Assert.Contains("youtube.com", core.Source, StringComparison.OrdinalIgnoreCase);

            var probe = await WaitForPlayerAsync(core, TimeSpan.FromSeconds(25));
            Assert.True(
                probe.Videos > 0 || probe.Player,
                $"YouTube loaded but no player appeared. title={probe.Title} href={probe.Href} text={probe.Text}");
            Assert.True(core.IsMuted);

            var command = await core.ExecuteScriptAsync(WallpaperHost.BuildPlayerStateScript(muted: true, paused: false));
            Assert.DoesNotContain("error:", command, StringComparison.OrdinalIgnoreCase);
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

    private static async Task<PlayerProbe> WaitForPlayerAsync(CoreWebView2 core, TimeSpan budget)
    {
        const string script =
            """
            (function(){
              var videos = document.getElementsByTagName('video').length;
              var player = !!(document.getElementById('movie_player') || document.querySelector('.html5-video-player, #player'));
              var text = document.body ? (document.body.innerText || '').slice(0, 180) : '';
              return { videos: videos, player: player, title: document.title || '', href: location.href || '', text: text };
            })()
            """;

        var deadline = DateTime.UtcNow + budget;
        PlayerProbe last = new();
        while (DateTime.UtcNow < deadline)
        {
            var raw = await core.ExecuteScriptAsync(script);
            last = JsonSerializer.Deserialize<PlayerProbe>(raw, JsonOptions) ?? new PlayerProbe();
            if (last.Videos > 0 || last.Player)
            {
                return last;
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
