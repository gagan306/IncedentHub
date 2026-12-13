using System.Net;
using System.Net.Sockets;

namespace IncidentHub.Api.Monitoring;

/// <summary>
/// Creates an HTTP handler that resolves the host itself, rejects private
/// addresses and connects only to a checked IP. This also protects against
/// DNS rebinding, because the address checked is the address connected to.
/// Redirects are not followed automatically.
/// </summary>
public static class SsrfProtectedHandler
{
    public static SocketsHttpHandler Create()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = ConnectAsync,
        };

        return handler;
    }

    private static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var port = context.DnsEndPoint.Port;

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        }
        catch (SocketException)
        {
            throw new HttpRequestException("DNS lookup failed.");
        }

        var safeAddresses = addresses.Where(SsrfGuard.IsPublicAddress).ToArray();
        if (safeAddresses.Length == 0)
        {
            throw new HttpRequestException("Blocked: the host resolves only to private or reserved addresses.");
        }

        Exception? lastError = null;
        foreach (var address in safeAddresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true,
            };

            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception error) when (error is SocketException or OperationCanceledException)
            {
                lastError = error;
                socket.Dispose();
                if (error is OperationCanceledException)
                {
                    throw;
                }
            }
        }

        throw new HttpRequestException("Could not connect to the host.", lastError);
    }
}
