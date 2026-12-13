using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Loopback CONNECT proxy for the donation window.
/// It connects to a checked public address and leaves TLS to the browser,
/// so the certificate is still validated for the original host name.
/// </summary>
internal sealed class DonationPageProxy : IDisposable
{
    private readonly ConcurrentDictionary<string, IPAddress> _pins = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task<IPAddress?>> _checks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _acceptLoop;
    private bool _disposed;

    internal DonationPageProxy(Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null)
    {
        _resolve = resolve ?? ((host, token) => Dns.GetHostAddressesAsync(host, token));
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = AcceptLoopAsync();
    }

    internal int Port { get; }

    internal void Pin(string host, IPAddress address)
    {
        if (string.IsNullOrWhiteSpace(host) || DonationLinks.IsNonPublicAddress(address))
        {
            return;
        }

        _pins[host] = address;
    }

    internal bool TryGetPin(string host, out IPAddress address) => _pins.TryGetValue(host, out address!);

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or OperationCanceledException or SocketException)
            {
                return;
            }

            _ = Task.Run(() => HandleClientAsync(client));
        }
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                if (client.Client.RemoteEndPoint is not IPEndPoint clientEndPoint || !IPAddress.IsLoopback(clientEndPoint.Address))
                {
                    return;
                }

                client.NoDelay = true;
                using var stream = client.GetStream();
                var header = await ReadHeaderAsync(stream, _stop.Token).ConfigureAwait(false);
                if (!TryParseConnect(header, out var host, out var port) || port != 443)
                {
                    await WriteStatusAsync(stream, "HTTP/1.1 405 Method Not Allowed\r\nConnection: close\r\n\r\n").ConfigureAwait(false);
                    return;
                }

                var address = await ResolveConnectAddressAsync(host, _stop.Token).ConfigureAwait(false);
                if (address is null || DonationLinks.IsNonPublicAddress(address))
                {
                    await WriteStatusAsync(stream, "HTTP/1.1 403 Forbidden\r\nConnection: close\r\n\r\n").ConfigureAwait(false);
                    return;
                }

                using var remote = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await remote.ConnectAsync(new IPEndPoint(address, port), _stop.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is SocketException or OperationCanceledException or ObjectDisposedException)
                {
                    await WriteStatusAsync(stream, "HTTP/1.1 502 Bad Gateway\r\nConnection: close\r\n\r\n").ConfigureAwait(false);
                    return;
                }

                await WriteStatusAsync(stream, "HTTP/1.1 200 Connection Established\r\n\r\n").ConfigureAwait(false);
                using var remoteStream = new NetworkStream(remote, ownsSocket: false);
                var upload = stream.CopyToAsync(remoteStream, _stop.Token);
                var download = remoteStream.CopyToAsync(stream, _stop.Token);
                await Task.WhenAny(upload, download).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is System.IO.IOException or ObjectDisposedException or OperationCanceledException or SocketException)
            {
                // The browser closed the tunnel, or the window is shutting down.
            }
        }
    }

    private async Task<IPAddress?> ResolveConnectAddressAsync(string host, CancellationToken cancellationToken)
    {
        if (TryGetCheckedAddress(host, out var pinned))
        {
            return DonationPagePolicy.ChooseConnectAddress(pinned, null);
        }

        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal))
        {
            return DonationPagePolicy.ChooseConnectAddress(null, [literal]);
        }

        var address = await EnsureCheckedAddressAsync(host, cancellationToken).ConfigureAwait(false);
        if (address is null || DonationLinks.IsNonPublicAddress(address))
        {
            return null;
        }

        return address;
    }

    internal bool TryGetCheckedAddress(string host, out IPAddress address)
    {
        if (_pins.TryGetValue(host, out address!))
        {
            return true;
        }

        address = null!;
        return false;
    }

    /// <summary>
    /// Check a frame or resource host and keep the public address already selected for that name.
    /// A later connection for that name waits for this check. A private or local address is refused.
    /// The certificate stays tied to the original host name.
    /// </summary>
    internal Task<IPAddress?> EnsureCheckedAddressAsync(string host, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return Task.FromResult<IPAddress?>(null);
        }

        if (TryGetCheckedAddress(host, out var pinned))
        {
            return Task.FromResult(DonationPagePolicy.ChooseConnectAddress(pinned, null));
        }

        var created = new TaskCompletionSource<IPAddress?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = _checks.GetOrAdd(host, created.Task);
        if (ReferenceEquals(pending, created.Task))
        {
            _ = CompleteCheckAsync(host, cancellationToken, created);
        }

        return pending;
    }

    private async Task CompleteCheckAsync(
        string host,
        CancellationToken cancellationToken,
        TaskCompletionSource<IPAddress?> created)
    {
        try
        {
            if (TryGetCheckedAddress(host, out var pinned))
            {
                created.TrySetResult(DonationPagePolicy.ChooseConnectAddress(pinned, null));
                return;
            }

            var resolved = await _resolve(host, cancellationToken).ConfigureAwait(false);
            var chosen = DonationPagePolicy.ChooseConnectAddress(null, resolved);
            if (chosen is not null && !DonationLinks.IsNonPublicAddress(chosen))
            {
                Pin(host, chosen);
                created.TrySetResult(chosen);
                return;
            }

            created.TrySetResult(null);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException or OperationCanceledException)
        {
            created.TrySetResult(null);
        }
        catch (Exception)
        {
            created.TrySetResult(null);
        }
        finally
        {
            _checks.TryRemove(host, out _);
        }
    }

    internal static bool TryParseConnect(string header, out string host, out int port)
    {
        host = string.Empty;
        port = 0;
        if (string.IsNullOrWhiteSpace(header))
        {
            return false;
        }

        var lineEnd = header.IndexOf('\n');
        var line = (lineEnd < 0 ? header : header[..lineEnd]).Trim();
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !parts[0].Equals("CONNECT", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var target = parts[1];
        if (target.StartsWith('['))
        {
            var end = target.IndexOf(']');
            if (end < 2 || end + 2 > target.Length || target[end + 1] != ':')
            {
                return false;
            }

            host = target[1..end];
            return int.TryParse(target[(end + 2)..], out port);
        }

        var split = target.LastIndexOf(':');
        if (split <= 0 || split == target.Length - 1)
        {
            return false;
        }

        host = target[..split];
        return int.TryParse(target[(split + 1)..], out port);
    }

    private static async Task<string> ReadHeaderAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[1024];
        var text = new StringBuilder();
        while (text.Length < 8192)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            text.Append(Encoding.ASCII.GetString(buffer, 0, read));
            if (text.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                break;
            }
        }

        return text.ToString();
    }

    private static Task WriteStatusAsync(NetworkStream stream, string status) =>
        stream.WriteAsync(Encoding.ASCII.GetBytes(status)).AsTask();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Cancel();
        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
            // Already stopped.
        }

        _stop.Dispose();
    }
}
