using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Engine;
using Microsoft.Extensions.AI;

namespace AnewHr.UnitTests.Support;

/// <summary>
/// A provider that answers from a script and records what it was sent (spec 0013, AC-9: no test reaches a real
/// provider). Each step of <see cref="Answers"/> serves one attempt: a text answer, a provider failure, or a wait for
/// the attempt's cancellation (a provider that does not answer).
/// </summary>
public sealed class FakeEngineProvider : IEngineProviderAdapter
{
    public EngineProvider Provider => EngineProvider.Anthropic;

    /// <summary>What each attempt answers, in order; an attempt with none left fails the test.</summary>
    public Queue<Func<CancellationToken, Task<ChatResponse>>> Answers { get; } = new();

    public ConnectionTestOutcome TestOutcome { get; set; } = ConnectionTestOutcome.Connected;

    /// <summary>Set to make the connection test wait until it is cancelled.</summary>
    public bool TestHangs { get; set; }

    /// <summary>Runs during a connection test, before it answers: a change of the set-up while it runs.</summary>
    public Func<Task>? DuringTest { get; set; }

    public List<(List<ChatMessage> Messages, ChatOptions? Options)> Requests { get; } = [];

    /// <summary>The keys the provider was handed, as their last four, in order: whose key each call used (S4).</summary>
    public List<string> KeysSeen { get; } = [];

    public List<string> ModelsSeen { get; } = [];

    public int Tests { get; private set; }

    public void Answer(string text) => Answers.Enqueue(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text))));

    /// <summary>An answer stopped at the output limit: the provider's <c>max_tokens</c> stop, finish reason Length.</summary>
    public void AnswerCutOff(string text) => Answers.Enqueue(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)) { FinishReason = ChatFinishReason.Length }));

    public void Fail(EngineUnavailableReason reason) => Answers.Enqueue(_ => throw new EngineProviderException(reason));

    public void Hang() => Answers.Enqueue(async token =>
    {
        await Task.Delay(Timeout.Infinite, token);
        throw new InvalidOperationException("unreachable");
    });

    public IChatClient CreateChatClient(string model, ProviderApiKey key)
    {
        KeysSeen.Add(key.LastFour);
        ModelsSeen.Add(model);
        return new ScriptedChatClient(this);
    }

    public async Task<ConnectionTestOutcome> TestConnectionAsync(string model, ProviderApiKey key, CancellationToken cancellationToken)
    {
        Tests++;
        KeysSeen.Add(key.LastFour);
        ModelsSeen.Add(model);
        if (DuringTest is not null)
        {
            await DuringTest();
        }

        if (TestHangs)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return TestOutcome;
    }

    private sealed class ScriptedChatClient(FakeEngineProvider provider) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            provider.Requests.Add(([.. messages], options));
            return provider.Answers.Count == 0
                ? throw new InvalidOperationException("The fake provider has no answer scripted for this attempt.")
                : provider.Answers.Dequeue()(cancellationToken);
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
