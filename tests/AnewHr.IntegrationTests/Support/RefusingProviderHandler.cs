namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Spec 0013, AC-9: the network of every test host's provider client. It refuses every request before anything
/// leaves the process, and counts them, so no test can reach a real provider — not even by mistake.
/// </summary>
public sealed class RefusingProviderHandler : HttpMessageHandler
{
    private int _refused;

    public int Refused => _refused;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _refused);
        throw new HttpRequestException("Tests never reach a provider (spec 0013, AC-9).");
    }

    // The factory disposes handlers it rotates; this one is shared by the host and stays usable.
    protected override void Dispose(bool disposing)
    {
    }
}
