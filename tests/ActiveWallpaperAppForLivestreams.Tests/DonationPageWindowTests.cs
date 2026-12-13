using System.Net;
using System.Net.Sockets;
using System.Text;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class DonationPageWindowTests
{
    [Fact]
    public async Task CheckAndSelectPublicAddress_ReturnsTheCheckedPublicAddress()
    {
        var chosen = IPAddress.Parse("1.1.1.1");
        var result = await DonationLinks.CheckAndSelectPublicAddressAsync(
            "https://wolf.org/support/",
            (_, _) => Task.FromResult(new[] { chosen, IPAddress.Parse("8.8.8.8") }));

        Assert.Equal(DonationLinks.PublicAddressCheck.Public, result.Check);
        Assert.Equal(chosen, result.Address);
    }

    [Fact]
    public async Task CheckAndSelectPublicAddress_RefusesPrivateMixedAndFailedLookups()
    {
        var mixed = await DonationLinks.CheckAndSelectPublicAddressAsync(
            "https://wolf.org/support/",
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("1.1.1.1"), IPAddress.Parse("10.0.0.1") }));
        Assert.Equal(DonationLinks.PublicAddressCheck.Private, mixed.Check);
        Assert.Null(mixed.Address);

        var local = await DonationLinks.CheckAndSelectPublicAddressAsync(
            "https://wolf.org/support/",
            (_, _) => Task.FromResult(new[] { IPAddress.Loopback }));
        Assert.Equal(DonationLinks.PublicAddressCheck.Private, local.Check);
        Assert.Null(local.Address);

        var failed = await DonationLinks.CheckAndSelectPublicAddressAsync(
            "https://wolf.org/support/",
            (_, _) => Task.FromResult(Array.Empty<IPAddress>()));
        Assert.Equal(DonationLinks.PublicAddressCheck.LookupFailed, failed.Check);
        Assert.Null(failed.Address);

        var rejected = await DonationLinks.CheckAndSelectPublicAddressAsync(
            "http://wolf.org/support/",
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("1.1.1.1") }));
        Assert.Equal(DonationLinks.PublicAddressCheck.Private, rejected.Check);
        Assert.Null(rejected.Address);
    }

    [Fact]
    public void ChooseConnectAddress_UsesThePinnedPublicAddressAndRefusesPrivateOnes()
    {
        var pinned = IPAddress.Parse("1.1.1.1");
        Assert.Equal(pinned, DonationPagePolicy.ChooseConnectAddress(pinned, [IPAddress.Parse("8.8.8.8")]));
        Assert.Null(DonationPagePolicy.ChooseConnectAddress(IPAddress.Parse("192.168.1.1"), null));
        Assert.Null(DonationPagePolicy.ChooseConnectAddress(IPAddress.Loopback, null));
        Assert.Null(DonationPagePolicy.ChooseConnectAddress(null, [IPAddress.Parse("1.1.1.1"), IPAddress.Parse("10.1.1.1")]));
        Assert.Null(DonationPagePolicy.ChooseConnectAddress(null, [IPAddress.Parse("169.254.1.1")]));
        Assert.Null(DonationPagePolicy.ChooseConnectAddress(null, []));
        Assert.Equal(
            IPAddress.Parse("8.8.8.8"),
            DonationPagePolicy.ChooseConnectAddress(null, [IPAddress.Parse("8.8.8.8")]));
    }

    [Fact]
    public void DonationPagePolicy_KeepsHttpsDocumentsAndTheCheckedHostNamePath()
    {
        Assert.True(DonationPagePolicy.IsAllowedDocumentUrl("https://wolf.org/support/"));
        Assert.True(DonationPagePolicy.IsBlankPage("about:blank"));
        Assert.False(DonationPagePolicy.IsAllowedDocumentUrl("http://wolf.org/support/"));
        Assert.False(DonationPagePolicy.IsAllowedDocumentUrl("https://127.0.0.1/"));
        Assert.False(DonationPagePolicy.IsAllowedDocumentUrl("file:///C:/temp"));
        Assert.True(DonationPagePolicy.SameDocument("https://wolf.org/support/#one", "https://wolf.org/support/"));
        Assert.False(DonationPagePolicy.SameDocument("https://example.org/", "https://wolf.org/support/"));
        Assert.Contains("--proxy-server=http://127.0.0.1:4567", DonationPagePolicy.BrowserArguments(4567), StringComparison.Ordinal);
        Assert.Contains("--disable-quic", DonationPagePolicy.BrowserArguments(4567), StringComparison.Ordinal);
        Assert.Equal("WebView2Donation", DonationPagePolicy.UserDataFolderName);
        Assert.EndsWith("WebView2Donation", DonationPagePolicy.UserDataFolder(), StringComparison.Ordinal);
    }

    [Fact]
    public void LaterRedirect_StaysClosedOnAnOutsideHostUnlessTheOverrideAllowsIt()
    {
        static bool CatalogOnly(string url) => url.Contains("wolf.org", StringComparison.OrdinalIgnoreCase);
        static bool OverrideOpen(string url) => DonationPagePolicy.IsAllowedDocumentUrl(url);

        Assert.True(DonationPagePolicy.RedirectMayStayOpen("https://wolf.org/support/", CatalogOnly));
        Assert.False(DonationPagePolicy.RedirectMayStayOpen("https://payments.example/checkout", CatalogOnly));
        Assert.True(DonationPagePolicy.RedirectMayStayOpen("https://payments.example/checkout", OverrideOpen));
        Assert.True(DonationPagePolicy.LandedPageMustClose("https://payments.example/checkout", CatalogOnly));
        Assert.False(DonationPagePolicy.LandedPageMustClose("https://wolf.org/support/", CatalogOnly));
        Assert.False(DonationPagePolicy.LandedPageMustClose("about:blank", CatalogOnly));
        Assert.False(DonationPagePolicy.LandedPageMustClose("https://payments.example/checkout", OverrideOpen));
    }

    [Fact]
    public async Task AboutRedirects_StayClosedWhenAHopLeavesTheCatalog()
    {
        var hops = new List<string>();
        var refused = await DonationLinks.ResolveAboutBrowserUrlAsync(
            "https://project.example/about",
            (url, _) =>
            {
                hops.Add(url);
                return Task.FromResult(
                    url.EndsWith("/about", StringComparison.Ordinal)
                        ? new DonationLinks.AboutRedirectHop(302, "https://outside.example/about")
                        : new DonationLinks.AboutRedirectHop(200, null));
            },
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            url => url.StartsWith("https://project.example/", StringComparison.Ordinal),
            CancellationToken.None);

        Assert.True(refused.HostRefused);
        Assert.Equal(string.Empty, refused.Url);
        Assert.Equal(new[] { "https://project.example/about" }, hops);

        var allowed = await DonationLinks.ResolveAboutBrowserUrlAsync(
            "https://project.example/about",
            (url, _) => Task.FromResult(
                url.StartsWith("https://project.example/", StringComparison.Ordinal)
                    ? new DonationLinks.AboutRedirectHop(302, "https://outside.example/about")
                    : new DonationLinks.AboutRedirectHop(200, null)),
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            _ => true,
            CancellationToken.None);

        Assert.False(allowed.HostRefused);
        Assert.Equal("https://outside.example/about", allowed.Url);
    }

    [Fact]
    public void TryParseConnect_ReadsTheHostAndPort()
    {
        Assert.True(DonationPageProxy.TryParseConnect("CONNECT wolf.org:443 HTTP/1.1\r\nHost: wolf.org:443\r\n\r\n", out var host, out var port));
        Assert.Equal("wolf.org", host);
        Assert.Equal(443, port);
        Assert.True(DonationPageProxy.TryParseConnect("CONNECT [2606:4700:4700::1111]:443 HTTP/1.1\r\n\r\n", out var ipv6, out var ipv6Port));
        Assert.Equal("2606:4700:4700::1111", ipv6);
        Assert.Equal(443, ipv6Port);
        Assert.False(DonationPageProxy.TryParseConnect("GET https://wolf.org/ HTTP/1.1\r\n\r\n", out _, out _));
    }

    [Fact]
    public async Task EnsureCheckedAddress_ReusesTheCheckedPublicAddressAndRefusesPrivateOnes()
    {
        var lookups = 0;
        using var proxy = new DonationPageProxy((_, _) =>
        {
            lookups++;
            return Task.FromResult(new[] { IPAddress.Parse("1.1.1.1") });
        });

        var first = await proxy.EnsureCheckedAddressAsync("cdn.example");
        var second = await proxy.EnsureCheckedAddressAsync("cdn.example");
        Assert.Equal(IPAddress.Parse("1.1.1.1"), first);
        Assert.Equal(first, second);
        Assert.Equal(1, lookups);
        Assert.True(proxy.TryGetPin("cdn.example", out var pinned));
        Assert.Equal(IPAddress.Parse("1.1.1.1"), pinned);

        using var local = new DonationPageProxy((_, _) => Task.FromResult(new[] { IPAddress.Loopback }));
        Assert.Null(await local.EnsureCheckedAddressAsync("local.example"));
        Assert.False(local.TryGetPin("local.example", out _));
    }

    [Fact]
    public async Task FrameConnect_WaitsForTheCheckedAddressAndRefusesAPrivateOne()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lookups = 0;
        using var proxy = new DonationPageProxy(async (_, _) =>
        {
            Interlocked.Increment(ref lookups);
            started.TrySetResult();
            await release.Task;
            return [IPAddress.Loopback];
        });

        var check = proxy.EnsureCheckedAddressAsync("frame.example");
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var connect = SendConnectAsync(proxy.Port, "CONNECT frame.example:443 HTTP/1.1\r\nHost: frame.example:443\r\n\r\n");
        await Task.Delay(200);
        Assert.False(connect.IsCompleted);
        release.TrySetResult();
        Assert.Null(await check);
        Assert.Contains("403", await connect, StringComparison.Ordinal);
        Assert.Equal(1, lookups);
        Assert.False(proxy.TryGetPin("frame.example", out _));
    }

    [Fact]
    public void Pin_DoesNotKeepAPrivateAddress()
    {
        using var proxy = new DonationPageProxy((_, _) => Task.FromResult(new[] { IPAddress.Parse("1.1.1.1") }));
        proxy.Pin("wolf.org", IPAddress.Parse("10.0.0.8"));
        Assert.False(proxy.TryGetPin("wolf.org", out _));
        proxy.Pin("wolf.org", IPAddress.Parse("1.1.1.1"));
        Assert.True(proxy.TryGetPin("wolf.org", out var pinned));
        Assert.Equal(IPAddress.Parse("1.1.1.1"), pinned);
    }

    [Fact]
    public async Task Proxy_RefusesAPrivateResolution()
    {
        using var proxy = new DonationPageProxy((_, _) => Task.FromResult(new[] { IPAddress.Parse("10.0.0.1") }));
        var response = await SendConnectAsync(proxy.Port, "CONNECT wolf.org:443 HTTP/1.1\r\nHost: wolf.org:443\r\n\r\n");
        Assert.Contains("403", response, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Proxy_RefusesALiteralPrivateAddressAndANonHttpsPort()
    {
        using var proxy = new DonationPageProxy((_, _) => Task.FromResult(new[] { IPAddress.Parse("1.1.1.1") }));
        var privateLiteral = await SendConnectAsync(proxy.Port, "CONNECT 192.168.0.4:443 HTTP/1.1\r\n\r\n");
        Assert.Contains("403", privateLiteral, StringComparison.Ordinal);

        var plainPort = await SendConnectAsync(proxy.Port, "CONNECT wolf.org:80 HTTP/1.1\r\n\r\n");
        Assert.Contains("405", plainPort, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Proxy_RefusesAConnectToAPinnedPrivateAddress()
    {
        using var proxy = new DonationPageProxy((_, _) => Task.FromResult(new[] { IPAddress.Parse("192.168.0.9") }));
        proxy.Pin("private.example", IPAddress.Parse("1.1.1.1"));
        var response = await SendConnectAsync(proxy.Port, "CONNECT other.example:443 HTTP/1.1\r\n\r\n");
        Assert.Contains("403", response, StringComparison.Ordinal);
    }

    private static async Task<string> SendConnectAsync(int port, string request)
    {
        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
        var stream = client.GetStream();
        var bytes = Encoding.ASCII.GetBytes(request);
        await stream.WriteAsync(bytes, timeout.Token);
        var buffer = new byte[256];
        var read = await stream.ReadAsync(buffer, timeout.Token);
        return Encoding.ASCII.GetString(buffer, 0, read);
    }
}
