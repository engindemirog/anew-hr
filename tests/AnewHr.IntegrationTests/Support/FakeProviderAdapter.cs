using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Engine;
using Microsoft.Extensions.AI;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// The provider of an integration host (spec 0013, AC-9): a connection test answers <see cref="Outcome"/>, a gateway
/// call answers <see cref="Answer"/>. It records whose key each call used, by its last four only.
/// </summary>
public sealed class FakeProviderAdapter : IEngineProviderAdapter
{
    public EngineProvider Provider => EngineProvider.Anthropic;

    public ConnectionTestOutcome Outcome { get; set; } = ConnectionTestOutcome.Connected;

    public string Answer { get; set; } = "{}";

    public Func<Task>? DuringTest { get; set; }

    public System.Collections.Concurrent.ConcurrentQueue<string> KeysSeen { get; } = new();

    public int Tests { get; private set; }

    public int Calls { get; private set; }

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
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            owner.Calls++;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, owner.Answer)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
