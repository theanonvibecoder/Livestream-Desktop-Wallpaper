using System.Net;
using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class DonationLandingTests
{
    private const string Donate = "https://www.rspb.org.uk/donate/make-a-donation";

    [Fact]
    public void HostMayOpen_AllowsCatalogHostsAndKeepsUnexpectedHostsClosed()
    {
        var hosts = DonationLinks.KnownCatalogHosts(
        [
            "https://wolf.org/support/",
            "https://www.rspb.org.uk/donate/make-a-donation",
            "https://explore.org/about-us"
        ]);
        Assert.True(DonationLinks.HostMayOpen("https://wolf.org/support/", hosts, allowUnexpectedHosts: false));
        Assert.True(DonationLinks.HostMayOpen("https://www.wolf.org/support/", hosts, allowUnexpectedHosts: false));
        Assert.True(DonationLinks.HostMayOpen("https://www.rspb.org.uk/", hosts, allowUnexpectedHosts: false));
        Assert.False(DonationLinks.HostMayOpen("https://example.org/donate", hosts, allowUnexpectedHosts: false));
        Assert.True(DonationLinks.HostMayOpen("https://example.org/donate", hosts, allowUnexpectedHosts: true));
        Assert.False(DonationLinks.HostMayOpen("http://wolf.org/support/", hosts, allowUnexpectedHosts: true));
        Assert.False(new Models.AppSettings().AllowUnexpectedDonationHosts);
        Assert.Contains("advised against", DonationLinks.UnexpectedHostOverrideWarning, StringComparison.Ordinal);
        Assert.Contains("unexpected host", DonationLinks.UnexpectedHostOverrideWarning, StringComparison.Ordinal);
    }

    [Fact]
    public void LandingCandidates_PreferSameSiteAboutThenHomeThenParent()
    {
        var candidates = DonationLinks.LandingCandidates(
            Donate,
            "https://rspb.org.uk/about");
        Assert.Equal(
            new[]
            {
                "https://rspb.org.uk/about",
                "https://www.rspb.org.uk/",
                "https://www.rspb.org.uk/donate"
            },
            candidates);
    }

    [Fact]
    public void LandingCandidates_KeepACrossSiteAboutAfterTheSameSitePages()
    {
        var candidates = DonationLinks.LandingCandidates(
            "https://wolf.org/support/extra",
            "https://example.org/about");
        Assert.Equal(
            new[]
            {
                "https://wolf.org/",
                "https://wolf.org/support",
                "https://example.org/about"
            },
            candidates);
    }

    [Fact]
    public void LandingCandidates_DropAnAboutPageThatFailsTheAddressRules()
    {
        var candidates = DonationLinks.LandingCandidates(
            "https://wolf.org/support/",
            "http://wolf.org/about");
        Assert.Equal(new[] { "https://wolf.org/" }, candidates);
        Assert.Empty(DonationLinks.LandingCandidates("https://wolf.org/", "https://user:secret@wolf.org/about"));
    }

    [Fact]
    public void ParentPage_StripsTheLastSegmentAndDropsTheQuery()
    {
        Assert.Equal(
            "https://preserve.nature.org/page/80429/donate",
            DonationLinks.ParentPage("https://preserve.nature.org/page/80429/donate/1?amount=10"));
        Assert.Equal("https://wolf.org/", DonationLinks.ParentPage("https://wolf.org/support/"));
        Assert.Null(DonationLinks.ParentPage("https://wolf.org/"));
        Assert.Null(DonationLinks.SiteHome("https://wolf.org/"));
    }

    [Theory]
    [InlineData("https://www.wolf.org/a", "https://wolf.org/b", true)]
    [InlineData("https://donate.wolf.org/give", "https://wolf.org/about", true)]
    [InlineData("https://wolf.org/a", "https://wolf.org.evil.com/a", false)]
    [InlineData("https://wolf.org/a", "https://notwolf.org/a", false)]
    public void SameSite_MatchesTheHostAndItsSubdomains(string left, string right, bool expected)
    {
        Assert.Equal(expected, DonationLinks.SameSite(left, right));
    }

    [Fact]
    public async Task Resolve_KeepsTheDonationPageWhenADirectOpenWorks()
    {
        var calls = new List<string>();
        var url = await DonationLinks.ResolveBrowserUrlAsync(
            Donate,
            "https://www.rspb.org.uk/about",
            (target, referrer, _) =>
            {
                calls.Add(referrer is null ? target : target + " ref");
                return Task.FromResult(new DonationLinks.DonationProbe(200, "<html>donate</html>", false));
            },
            CancellationToken.None);

        Assert.Equal(Donate, url);
        Assert.Equal(new[] { Donate }, calls);
    }

    [Fact]
    public async Task Resolve_UsesTheAboutPageWhenADirectOpenIsRefused()
    {
        var url = await DonationLinks.ResolveBrowserUrlAsync(
            Donate,
            "https://www.rspb.org.uk/about",
            (target, referrer, _) =>
            {
                if (referrer is not null)
                {
                    return Task.FromResult(new DonationLinks.DonationProbe(200, "ok", false));
                }

                if (target == Donate)
                {
                    return Task.FromResult(new DonationLinks.DonationProbe(403, "The request is blocked.", false));
                }

                return Task.FromResult(new DonationLinks.DonationProbe(200, "about", false));
            },
            CancellationToken.None);

        Assert.Equal("https://www.rspb.org.uk/about", url);
    }

    [Fact]
    public async Task Resolve_UsesTheSiteHomeWhenTheDonatePathStaysBlocked()
    {
        var url = await DonationLinks.ResolveBrowserUrlAsync(
            Donate,
            "https://other.example/about",
            (target, _, _) =>
            {
                var status = target == "https://www.rspb.org.uk/" ? 200 : 403;
                return Task.FromResult(new DonationLinks.DonationProbe(status, "The request is blocked.", false));
            },
            CancellationToken.None);

        Assert.Equal("https://www.rspb.org.uk/", url);
    }

    [Fact]
    public async Task Resolve_UsesTheParentWhenTheHomePageIsAlsoBlocked()
    {
        var url = await DonationLinks.ResolveBrowserUrlAsync(
            Donate,
            null,
            (target, _, _) =>
            {
                var status = target == "https://www.rspb.org.uk/donate" ? 200 : 403;
                return Task.FromResult(new DonationLinks.DonationProbe(status, "403 Forbidden", false));
            },
            CancellationToken.None);

        Assert.Equal("https://www.rspb.org.uk/donate", url);
    }

    [Fact]
    public async Task Resolve_KeepsTheDonationPageWhenEverySameSitePageIsBlocked()
    {
        var url = await DonationLinks.ResolveBrowserUrlAsync(
            Donate,
            null,
            (_, _, _) => Task.FromResult(new DonationLinks.DonationProbe(403, "403 Forbidden", false)),
            CancellationToken.None);

        Assert.Equal(Donate, url);
    }

    [Fact]
    public async Task Resolve_LeavesABrowserChallengeToTheBrowser()
    {
        var calls = 0;
        var url = await DonationLinks.ResolveBrowserUrlAsync(
            Donate,
            "https://www.rspb.org.uk/about",
            (_, _, _) =>
            {
                calls++;
                return Task.FromResult(new DonationLinks.DonationProbe(403, "<title>Just a moment...</title>", false));
            },
            CancellationToken.None);

        Assert.Equal(Donate, url);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Resolve_KeepsTheDonationPageWhenTheCheckFails()
    {
        var url = await DonationLinks.ResolveBrowserUrlAsync(
            Donate,
            "https://www.rspb.org.uk/about",
            (_, _, _) => Task.FromResult(new DonationLinks.DonationProbe(0, null, true)),
            CancellationToken.None);

        Assert.Equal(Donate, url);
    }

    [Fact]
    public void HardDenial_IgnoresAChallengePageAndASuccessfulDocument()
    {
        Assert.True(DonationLinks.IsHardDenial(new DonationLinks.DonationProbe(403, "The request is blocked.", false)));
        Assert.False(DonationLinks.IsHardDenial(new DonationLinks.DonationProbe(403, "Just a moment", false)));
        Assert.False(DonationLinks.IsHardDenial(new DonationLinks.DonationProbe(200, "donate", false)));
        Assert.False(DonationLinks.IsHardDenial(new DonationLinks.DonationProbe(0, null, true)));
    }

    [Fact]
    public void SelectPublicAddress_SkipsPrivateAndKeepsAPublicOne()
    {
        Assert.Null(DonationLinks.SelectPublicAddress(new[] { IPAddress.Parse("10.1.2.3"), IPAddress.Parse("127.0.0.1") }));
        Assert.Equal(IPAddress.Parse("1.1.1.1"), DonationLinks.SelectPublicAddress(new[]
        {
            IPAddress.Parse("192.168.1.9"),
            IPAddress.Parse("1.1.1.1")
        }));
        Assert.True(DonationLinks.IsNonPublicAddress(IPAddress.Parse("169.254.169.254")));
        Assert.True(DonationLinks.IsNonPublicAddress(IPAddress.Parse("::1")));
        Assert.True(DonationLinks.IsNonPublicAddress(IPAddress.Parse("fd00::1")));
        Assert.False(DonationLinks.IsNonPublicAddress(IPAddress.Parse("8.8.8.8")));
        Assert.True(DonationLinks.RequestedHostWasPrivate(0, true));
        Assert.False(DonationLinks.RequestedHostWasPrivate(1, true));
    }

    [Fact]
    public async Task Resolve_KeepsTheOriginalPageClosedWhenThatHostIsPrivate()
    {
        var url = await DonationLinks.ResolveBrowserUrlAsync(
            Donate,
            "https://www.rspb.org.uk/about",
            (_, _, _) => Task.FromResult(new DonationLinks.DonationProbe(0, null, true, true)),
            CancellationToken.None);

        Assert.Equal(string.Empty, url);
    }

    [Fact]
    public async Task BrowserOpen_RefusesANameThatHasAPrivateAddress()
    {
        Assert.True(await DonationLinks.HasNonGlobalAddressAsync(
            "https://donate.example/give",
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("10.9.8.7"), IPAddress.Parse("1.1.1.1") })));
        Assert.False(await DonationLinks.HasNonGlobalAddressAsync(
            "https://donate.example/give",
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("1.1.1.1") })));
        Assert.False(await DonationLinks.HasNonGlobalAddressAsync(
            "https://1.1.1.1/donate"));
        Assert.True(await DonationLinks.HasNonGlobalAddressAsync("https://10.2.3.4/donate"));
        Assert.True(await DonationLinks.HasNonGlobalAddressAsync(
            "https://donate.example/give",
            (_, _) => throw new System.Net.Sockets.SocketException()));
        Assert.True(await DonationLinks.HasNonGlobalAddressAsync(
            "https://donate.example/give",
            (_, _) => Task.FromResult(Array.Empty<IPAddress>())));
        Assert.Equal(
            DonationLinks.PublicAddressCheck.LookupFailed,
            await DonationLinks.ClassifyPublicAddressAsync(
                "https://donate.example/give",
                (_, _) => throw new System.Net.Sockets.SocketException()));
        Assert.Equal(
            DonationLinks.PublicAddressCheck.Private,
            await DonationLinks.ClassifyPublicAddressAsync(
                "https://donate.example/give",
                (_, _) => Task.FromResult(new[] { IPAddress.Parse("10.0.0.8") })));
        Assert.Equal(
            DonationLinks.PublicAddressCheck.Public,
            await DonationLinks.ClassifyPublicAddressAsync(
                "https://donate.example/give",
                (_, _) => Task.FromResult(new[] { IPAddress.Parse("1.1.1.1") })));
        Assert.Equal("That name could not be looked up.", DonationLinks.LookupFailedDetail);
        Assert.NotEqual(DonationLinks.PrivateNetworkDetail, DonationLinks.LookupFailedDetail);
    }

    [Fact]
    public async Task AboutRedirects_RecheckEachHopAndRefuseAPrivateHop()
    {
        var hops = new List<string>();
        var result = await DonationLinks.ResolveAboutBrowserUrlAsync(
            "https://project.example/about",
            (url, _) =>
            {
                hops.Add(url);
                if (url == "https://project.example/about")
                {
                    return Task.FromResult(new DonationLinks.AboutRedirectHop(302, "https://project.example/about-us"));
                }

                return Task.FromResult(new DonationLinks.AboutRedirectHop(200, null));
            },
            (url, _) => Task.FromResult(
                url.Contains("about-us", StringComparison.Ordinal)
                    ? DonationLinks.PublicAddressCheck.Private
                    : DonationLinks.PublicAddressCheck.Public),
            CancellationToken.None);

        Assert.Equal(string.Empty, result.Url);
        Assert.Equal(DonationLinks.PublicAddressCheck.Private, result.Check);
        Assert.Equal(new[] { "https://project.example/about" }, hops);
    }

    [Fact]
    public async Task AboutRedirects_OpenTheFinalPublicHop()
    {
        var result = await DonationLinks.ResolveAboutBrowserUrlAsync(
            "https://project.example/about",
            (url, _) => Task.FromResult(
                url.EndsWith("/about", StringComparison.Ordinal)
                    ? new DonationLinks.AboutRedirectHop(302, "/about-us")
                    : new DonationLinks.AboutRedirectHop(200, null)),
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            CancellationToken.None);

        Assert.Equal("https://project.example/about-us", result.Url);
        Assert.Equal(DonationLinks.PublicAddressCheck.Public, result.Check);
    }

    [Fact]
    public async Task DonationRedirects_OpenTheFinalPublicCatalogHop()
    {
        var result = await DonationLinks.ResolveDonationRedirectsAsync(
            "https://project.example/give",
            (url, _) => Task.FromResult(
                url.EndsWith("/give", StringComparison.Ordinal)
                    ? new DonationLinks.AboutRedirectHop(302, "https://project.example/donate")
                    : new DonationLinks.AboutRedirectHop(200, null)),
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            url => url.StartsWith("https://project.example/", StringComparison.Ordinal),
            CancellationToken.None);

        Assert.Equal("https://project.example/donate", result.Url);
        Assert.Equal(DonationLinks.PublicAddressCheck.Public, result.Check);
        Assert.False(result.HostRefused);
    }

    [Fact]
    public async Task DonationRedirects_RefuseAHopOutsideTheKnownHosts()
    {
        var hops = new List<string>();
        var result = await DonationLinks.ResolveDonationRedirectsAsync(
            "https://project.example/give",
            (url, _) =>
            {
                hops.Add(url);
                return Task.FromResult(new DonationLinks.AboutRedirectHop(302, "https://other.example/donate"));
            },
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            url => url.StartsWith("https://project.example/", StringComparison.Ordinal),
            CancellationToken.None);

        Assert.Equal(string.Empty, result.Url);
        Assert.True(result.HostRefused);
        Assert.Equal(DonationLinks.DonationOpenRefusal.UnexpectedHost, result.Refusal);
        Assert.Equal(new[] { "https://project.example/give" }, hops);
    }

    [Fact]
    public async Task DonationRedirects_RefuseAPrivateHop()
    {
        var result = await DonationLinks.ResolveDonationRedirectsAsync(
            "https://project.example/give",
            (_, _) => Task.FromResult(new DonationLinks.AboutRedirectHop(302, "https://project.example/next")),
            (url, _) => Task.FromResult(
                url.EndsWith("/next", StringComparison.Ordinal)
                    ? DonationLinks.PublicAddressCheck.Private
                    : DonationLinks.PublicAddressCheck.Public),
            _ => true,
            CancellationToken.None);

        Assert.Equal(string.Empty, result.Url);
        Assert.Equal(DonationLinks.PublicAddressCheck.Private, result.Check);
        Assert.Equal(DonationLinks.DonationOpenRefusal.Private, result.Refusal);
        Assert.Equal(DonationLinks.PrivateNetworkDetail, DonationLinks.DonationRefusalMessage(result).Detail);
        Assert.False(result.HostRefused);
    }

    [Fact]
    public void KnownCatalogHosts_IncludeOnlyObservedAboutRedirectHosts()
    {
        var hosts = DonationLinks.KnownCatalogHosts(["https://explore.org/about-us"]);
        Assert.Contains("explore.org", hosts);
        Assert.Empty(DonationLinks.ObservedAboutRedirectHosts);
    }

    [Fact]
    public async Task DonationRedirects_RefuseWhenTheProbeCannotCheckThePage()
    {
        var result = await DonationLinks.ResolveDonationRedirectsAsync(
            "https://project.example/give",
            (_, _) => throw new System.Net.Http.HttpRequestException("blocked"),
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            _ => true,
            CancellationToken.None);

        Assert.Equal(string.Empty, result.Url);
        Assert.Equal(DonationLinks.DonationOpenRefusal.ProbeFailed, result.Refusal);
        var message = DonationLinks.DonationRefusalMessage(result);
        Assert.Equal(DonationLinks.ProbeFailedDetail, message.Detail);
        Assert.NotEqual(DonationLinks.PrivateNetworkDetail, message.Detail);
    }

    [Fact]
    public async Task DonationRedirects_FinishWhenTheFifthResponseIsStillARedirect()
    {
        var hops = 0;
        var result = await DonationLinks.ResolveDonationRedirectsAsync(
            "https://project.example/give",
            (_, _) =>
            {
                hops++;
                return Task.FromResult(
                    hops <= 5
                        ? new DonationLinks.AboutRedirectHop(302, "https://project.example/step-" + hops)
                        : new DonationLinks.AboutRedirectHop(200, null));
            },
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            _ => true,
            CancellationToken.None);

        Assert.Equal("https://project.example/step-5", result.Url);
        Assert.Equal(DonationLinks.PublicAddressCheck.Public, result.Check);
        Assert.Equal(DonationLinks.DonationOpenRefusal.None, result.Refusal);
        Assert.Equal(6, hops);
    }

    [Fact]
    public async Task DonationRedirects_RefuseALoopWithoutCallingItPrivate()
    {
        var result = await DonationLinks.ResolveDonationRedirectsAsync(
            "https://project.example/give",
            (_, _) => Task.FromResult(new DonationLinks.AboutRedirectHop(302, "https://project.example/give")),
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            _ => true,
            CancellationToken.None);

        Assert.Equal(string.Empty, result.Url);
        Assert.Equal(DonationLinks.DonationOpenRefusal.TooManyRedirects, result.Refusal);
        var message = DonationLinks.DonationRefusalMessage(result);
        Assert.Equal(DonationLinks.TooManyRedirectsDetail, message.Detail);
        Assert.DoesNotContain("private network", message.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DonationRedirects_NameAFailedLookup()
    {
        var result = await DonationLinks.ResolveDonationRedirectsAsync(
            "https://project.example/give",
            (_, _) => Task.FromResult(new DonationLinks.AboutRedirectHop(200, null)),
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.LookupFailed),
            _ => true,
            CancellationToken.None);

        Assert.Equal(DonationLinks.DonationOpenRefusal.LookupFailed, result.Refusal);
        Assert.Equal(DonationLinks.LookupFailedDetail, DonationLinks.DonationRefusalMessage(result).Detail);
    }

    [Fact]
    public async Task DonationRedirects_NameAnUnexpectedHost()
    {
        var result = await DonationLinks.ResolveDonationRedirectsAsync(
            "https://project.example/give",
            (_, _) => Task.FromResult(new DonationLinks.AboutRedirectHop(302, "https://other.example/donate")),
            (_, _) => Task.FromResult(DonationLinks.PublicAddressCheck.Public),
            url => url.StartsWith("https://project.example/", StringComparison.Ordinal),
            CancellationToken.None);

        Assert.True(result.HostRefused);
        Assert.Equal(DonationLinks.DonationOpenRefusal.UnexpectedHost, result.Refusal);
        Assert.Equal(DonationLinks.UnexpectedHostDetail, DonationLinks.DonationRefusalMessage(result).Detail);
    }

    [Fact]
    public void AboutRefusal_SaysTheAboutPageStayedClosed()
    {
        Assert.Equal(
            "About page stayed closed",
            DonationLinks.BlockedOpenTitle(aboutPage: true, DonationLinks.PublicAddressCheck.Private));
        Assert.Equal(
            "About page stayed closed",
            DonationLinks.BlockedOpenTitle(aboutPage: true, DonationLinks.PublicAddressCheck.LookupFailed));
        Assert.Equal("About page stayed closed", DonationLinks.UnexpectedHostTitleFor(aboutPage: true));
        Assert.Equal("Donation page stayed closed", DonationLinks.UnexpectedHostTitleFor(aboutPage: false));
        Assert.Equal("That link points at a private network.", DonationLinks.PrivateNetworkDetail);
        Assert.Equal("That name could not be looked up.", DonationLinks.LookupFailedDetail);
        Assert.Equal("That link is not on a catalog host.", DonationLinks.UnexpectedHostDetail);
    }
}
