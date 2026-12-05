using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Engine;
using Microsoft.Extensions.AI;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// The provider of an integration host (spec 0013, AC-9): a connection test answers <see cref="Outcome"/>, a gateway
/// call answers the next entry of <see cref="Script"/> (spec 0014: an answer text, or an
/// <see cref="EngineUnavailableReason"/> to fail with), else <see cref="Answer"/>. It records whose key each call used,
/// by its last four only, and the messages each call carried (to prove what reached the provider). It never reaches a
/// network.
/// </summary>
public sealed class FakeProviderAdapter : IEngineProviderAdapter
{
    public EngineProvider Provider => EngineProvider.Anthropic;

    public ConnectionTestOutcome Outcome { get; set; } = ConnectionTestOutcome.Connected;

    public string Answer { get; set; } = "{}";

    public Func<Task>? DuringTest { get; set; }

    /// <summary>Spec 0014: the next gateway calls' answers, in order — a <see cref="string"/> or an <see cref="EngineUnavailableReason"/>.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<object> Script { get; } = new();

    /// <summary>Spec 0014: runs inside each gateway call before it answers (to hold a call open, or to wait for a cancellation).</summary>
    public Func<CancellationToken, Task>? DuringCall { get; set; }

    /// <summary>Spec 0014: the messages of every gateway call, in order.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<IReadOnlyList<ChatMessage>> MessagesSeen { get; } = new();

    public System.Collections.Concurrent.ConcurrentQueue<string> KeysSeen { get; } = new();

    public int Tests { get; private set; }

    private int _calls;

    public int Calls => _calls;

    public IChatClient CreateChatClient(string model, ProviderApiKey key)
    {
        KeysSeen.Enqueue(key.LastFour);
        return new Client(this);
    }

    public async Task<ConnectionTestOutcome> TestConnectionAsync(string model, ProviderApiKey key, CancellationToken cancellationToken)
    {
        Tests++;
        KeysSeen.Enqueue(key.LastFour);
        if (DuringTest is not null)
        {
            await DuringTest();
        }

        return Outcome;
    }

    private sealed class Client(FakeProviderAdapter owner) : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref owner._calls);
            owner.MessagesSeen.Enqueue([.. messages]);
            if (owner.DuringCall is not null)
            {
                await owner.DuringCall(cancellationToken);
            }

            object? next = owner.Script.TryDequeue(out object? scripted) ? scripted : null;
            return next switch
            {
                EngineUnavailableReason reason => throw new EngineProviderException(reason),
                string answer => new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)),
                _ => new ChatResponse(new ChatMessage(ChatRole.Assistant, owner.Answer)),
            };
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
