using System.Net;
using System.Net.Sockets;

namespace AnewHr.Infrastructure.Webhooks;

/// <summary>
/// Opens the TCP connection of a webhook attempt to an address that was already checked (spec 0024, AC-2; plan A-8).
/// It is given an <see cref="IPEndPoint"/>, never a name, so nothing resolves again after the check.
/// </summary>
public interface IWebhookConnector
{
    ValueTask<Stream> ConnectAsync(IPEndPoint endPoint, CancellationToken cancellationToken);
}

/// <summary>The product's connector: a plain TCP connection to exactly the checked address and port.</summary>
public sealed class SocketWebhookConnector : IWebhookConnector
{
    public async ValueTask<Stream> ConnectAsync(IPEndPoint endPoint, CancellationToken cancellationToken)
    {
        var socket = new Socket(endPoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(endPoint, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
