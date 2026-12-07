using System.Collections.Concurrent;
using System.Net;
using AnewHr.Application.Common.Integrations;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Spec 0024: the test host's resolver — no test asks a real DNS server. A name answers what the test set for it (and can
/// be changed between registration and sending: DNS rebinding), every other name does not resolve. Names are synthetic
/// (<c>.example.test</c>); <see cref="Public"/> is an address outside every refused range, never connected to — the test
/// connector maps it to the stub receiver.
/// </summary>
public sealed class TestHostResolver : IHostResolver
{
    public static readonly IPAddress Public = IPAddress.Parse("93.184.215.14");

    public const string Hooks = "hooks.example.test";

    private readonly ConcurrentDictionary<string, IPAddress[]> _names = new(StringComparer.OrdinalIgnoreCase);

    public TestHostResolver() => Set(Hooks, Public);

    /// <summary>How many lookups were asked, of any name.</summary>
    public int Lookups => _lookups;

    private int _lookups;

    public void Set(string host, params IPAddress[] addresses) => _names[host] = addresses;

    public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _lookups);
        return Task.FromResult<IReadOnlyList<IPAddress>>(_names.TryGetValue(host, out IPAddress[]? found) ? found : []);
    }
}
