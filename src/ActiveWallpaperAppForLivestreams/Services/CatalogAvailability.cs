using System.Collections.Concurrent;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Asks YouTube which catalog streams are broadcasting now. Failed checks are left out of the map
/// so a blip is not shown as "offline".
/// </summary>
internal static class CatalogAvailability
{
    internal static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(15);

    /// <summary>
    /// One document at a time. A burst of channel pages is what YouTube answers with a shell
    /// that still looks like a YouTube document and then gets recorded as "not live".
    /// </summary>
    internal const int ProbeParallelism = 1;

    internal static readonly TimeSpan ProbeGap = TimeSpan.FromSeconds(2);

    /// <summary>Let the selected stream's own lookup finish before the catalog sweep starts.</summary>
    internal static readonly TimeSpan InitialProbeDelay = TimeSpan.FromSeconds(20);

    internal static async Task<IReadOnlyDictionary<string, bool>> ProbeAsync(
        IEnumerable<CatalogStream> streams,
        CancellationToken cancellationToken = default)
    {
        var list = streams.Where(stream => !string.IsNullOrWhiteSpace(stream.Id)).ToList();
        var results = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var channelChecks = new ConcurrentDictionary<string, Task<bool?>>(StringComparer.Ordinal);
        var videoChecks = new ConcurrentDictionary<string, Task<bool?>>(StringComparer.Ordinal);
        using var gate = new SemaphoreSlim(ProbeParallelism);

        await Task.WhenAll(list.Select(stream => ProbeOneAsync(
            stream,
            results,
            channelChecks,
            videoChecks,
            gate,
            cancellationToken))).ConfigureAwait(false);

        return results;
    }

    private static async Task ProbeOneAsync(
        CatalogStream stream,
        ConcurrentDictionary<string, bool> results,
        ConcurrentDictionary<string, Task<bool?>> channelChecks,
        ConcurrentDictionary<string, Task<bool?>> videoChecks,
        SemaphoreSlim gate,
        CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var available = await ProbeStreamAsync(stream, channelChecks, videoChecks, cancellationToken)
                .ConfigureAwait(false);
            if (available is bool value)
            {
                results[stream.Id] = value;
            }

            await Task.Delay(ProbeGap, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.IO.IOException)
        {
            // Leave this stream unknown.
        }
        finally
        {
            gate.Release();
        }
    }

    private static Task<bool?> ProbeStreamAsync(
        CatalogStream stream,
        ConcurrentDictionary<string, Task<bool?>> channelChecks,
        ConcurrentDictionary<string, Task<bool?>> videoChecks,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(stream.Url)
            && Uri.TryCreate(stream.Url, UriKind.Absolute, out var uri)
            && YouTubeUrlHelper.TryExtractVideoId(uri, out var videoId))
        {
            return videoChecks.GetOrAdd(
                videoId,
                id => YouTubeUrlHelper.TryProbePlaybackAvailableAsync(
                    "https://www.youtube.com/watch?v=" + id,
                    channelId: null,
                    cancellationToken));
        }

        if (!string.IsNullOrWhiteSpace(stream.ChannelId))
        {
            return channelChecks.GetOrAdd(
                stream.ChannelId,
                id => YouTubeUrlHelper.TryProbePlaybackAvailableAsync(stream.Url, id, cancellationToken));
        }

        return YouTubeUrlHelper.TryProbePlaybackAvailableAsync(stream.Url, stream.ChannelId, cancellationToken);
    }
}
