using System.Collections.Concurrent;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Spec 0013, AC-9: the network of every test host's provider client. It refuses every request before anything
/// leaves the process, and counts them, so no test can reach a real provider — not even by mistake. A test may set
/// <see cref="Answer"/> to have it answer in process instead, offline, as a provider would (review L-6: a 401).
/// </summary>
public sealed class RefusingProviderHandler : HttpMessageHandler
{
    private int _refused;

    public int Refused => _refused;

    /// <summary>When set, every request is answered by it in process (and recorded), never sent.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage>? Answer { get; set; }

    /// <summary>The requests answered offline, as "METHOD path | authorization header".</summary>
    public ConcurrentQueue<string> Answered { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Answer is { } answer)
        {
            Answered.Enqueue($"{request.Method} {request.RequestUri?.AbsolutePath} | {request.Headers.Authorization}");
            return Task.FromResult(answer(request));
        }

        Interlocked.Increment(ref _refused);
        throw new HttpRequestException("Tests never reach a provider (spec 0013, AC-9).");
    }

    // The factory disposes handlers it rotates; this one is shared by the host and stays usable.
    protected override void Dispose(bool disposing)
    {
    }
}
