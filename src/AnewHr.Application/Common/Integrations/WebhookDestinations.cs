using System.Net;

namespace AnewHr.Application.Common.Integrations;

/// <summary>How a destination was judged (spec 0024, AC-2).</summary>
public enum DestinationVerdict
{
    Allowed,
    NotAllowed,
    HostNotFound,
}

/// <summary>A destination's verdict and, when allowed, every address it resolved to — each one checked.</summary>
public sealed record DestinationCheck(DestinationVerdict Verdict, IReadOnlyList<IPAddress> Addresses);

/// <summary>
/// The installation's one exception to <see cref="DestinationPolicy"/> (spec 0024, Clarify, Development receiver): at
/// most one <c>https://localhost:&lt;port&gt;</c> destination, honoured only in the Development environment (the product
/// refuses to start with it set anywhere else). <see langword="null"/> port: no exception at all.
/// </summary>
public sealed record WebhookDevelopmentReceiver(int? LoopbackPort)
{
    public static WebhookDevelopmentReceiver None { get; } = new((int?)null);
}

/// <summary>
/// Judges a webhook destination (spec 0024, Clarify, The address; AC-2), at registration, at enabling and before every
/// connection: an IP literal is checked as is; a name is resolved (<see cref="IHostResolver"/>, at most 5 s) and refused
/// when it does not resolve or when <b>any</b> address it resolves to is refused. <c>localhost</c> and names under
/// <c>.localhost</c> are refused without asking a resolver, except the development receiver: the name <c>localhost</c>
/// exactly (or <c>localhost.</c>, case ignored) on its one port — never a name under it (VERIFY round 1, F-4).
/// </summary>
public sealed class WebhookDestinations(IHostResolver resolver, WebhookDevelopmentReceiver development)
{
    public async Task<DestinationCheck> CheckAsync(string host, int port, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host.Trim('[', ']'), out IPAddress? literal) && host.Any(c => c is '.' or ':'))
        {
            return Judge([literal], isDevelopmentReceiver: false);
        }

        bool isLocalhost = IsLocalhostName(host);
        bool isReceiver = IsDevelopmentReceiverName(host) && IsDevelopmentReceiver(port);
        if (isLocalhost && !isReceiver)
        {
            return new DestinationCheck(DestinationVerdict.NotAllowed, []);
        }

        IReadOnlyList<IPAddress> addresses;
        using (var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            bounded.CancelAfter(IHostResolver.Timeout);
            try
            {
                addresses = await resolver.ResolveAsync(host, bounded.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                addresses = [];
            }
        }

        return addresses.Count == 0
            ? new DestinationCheck(DestinationVerdict.HostNotFound, [])
            : Judge(addresses, isReceiver);
    }

    public Task<DestinationCheck> CheckAsync(WebhookAddress address, CancellationToken cancellationToken) =>
        CheckAsync(address.Host, address.Port, cancellationToken);

    private static DestinationCheck Judge(IReadOnlyList<IPAddress> addresses, bool isDevelopmentReceiver)
    {
        // The development receiver: the name localhost on its one port may reach loopback addresses, nothing else.
        bool allowed = isDevelopmentReceiver
            ? addresses.All(IPAddress.IsLoopback)
            : addresses.All(DestinationPolicy.IsAllowed);
        return allowed ? new DestinationCheck(DestinationVerdict.Allowed, addresses) : new DestinationCheck(DestinationVerdict.NotAllowed, []);
    }

    private bool IsDevelopmentReceiver(int port) => development.LoopbackPort is { } allowed && allowed == port;

    /// <summary>The development receiver's name: <c>localhost</c> or <c>localhost.</c> exactly, case ignored.</summary>
    private static bool IsDevelopmentReceiverName(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || string.Equals(host, "localhost.", StringComparison.OrdinalIgnoreCase);

    private static bool IsLocalhostName(string host)
    {
        string name = host.TrimEnd('.');
        return string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
    }
}
