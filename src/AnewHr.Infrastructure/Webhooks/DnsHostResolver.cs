using System.Net;
using System.Net.Sockets;
using AnewHr.Application.Common.Integrations;

namespace AnewHr.Infrastructure.Webhooks;

/// <summary>The system's resolver (spec 0024, Clarify, The address): a name that does not resolve answers no address.</summary>
public sealed class DnsHostResolver : IHostResolver
{
    public async Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        try
        {
            return await Dns.GetHostAddressesAsync(host, cancellationToken);
        }
        catch (SocketException)
        {
            return [];
        }
        catch (ArgumentException)
        {
            return [];
        }
    }
}
