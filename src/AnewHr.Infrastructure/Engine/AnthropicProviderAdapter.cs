using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Engine;
using Anthropic;
using Anthropic.Exceptions;
using Microsoft.Extensions.AI;

namespace AnewHr.Infrastructure.Engine;

/// <summary>
/// Anthropic (Claude) behind the gateway (spec 0013; A3: the only use of a provider SDK). Every client is made for one
/// call with the organization's own key (S4), over the <c>anthropic</c> HttpClient (no logging handlers), with the
/// SDK's OpenTelemetry off and the production base URL fixed (no environment variable can redirect it). SDK failures
/// are rewrapped by reason only — the SDK's message can echo request details (S7).
/// <list type="bullet">
/// <item>Gateway calls: Microsoft.Extensions.AI's <see cref="IChatClient"/> over the Messages API, at most two quick
/// retries (the SDK retries connection errors, timeouts, 408, 409, 429 and 5xx only), each attempt bounded by the
/// gateway.</item>
/// <item>Connection test: <c>GET /v1/models/{model}</c> — no prompt, no organization data, no cost — one try, 15 s.</item>
/// </list>
/// </summary>
public sealed class AnthropicProviderAdapter(IHttpClientFactory httpClients) : IEngineProviderAdapter
{
    public const string HttpClientName = "anthropic";

    public static readonly Uri ProductionBaseUrl = new("https://api.anthropic.com");

    /// <summary>The connection test's limit (spec 0013, Limits): no answer within it is "unreachable".</summary>
    public static readonly TimeSpan ConnectionTestLimit = TimeSpan.FromSeconds(15);

    /// <summary>Quick retries of a passing failure within one gateway attempt (Clarify, Answers).</summary>
    public const int GatewayRetries = 2;

    public EngineProvider Provider => EngineProvider.Anthropic;

    public IChatClient CreateChatClient(string model, ProviderApiKey key) =>
        new ProviderFailureChatClient(ClientFor(key, GatewayRetries, AttemptTimeout).AsIChatClient(model));

    public async Task<ConnectionTestOutcome> TestConnectionAsync(string model, ProviderApiKey key, CancellationToken cancellationToken)
    {
        AnthropicClient client = ClientFor(key, maxRetries: 0, ConnectionTestLimit);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ConnectionTestLimit);
        try
        {
            await client.Models.Retrieve(model, cancellationToken: limit.Token);
            return ConnectionTestOutcome.Connected;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return ReasonOf(failure) switch
            {
                EngineUnavailableReason.KeyRejected => ConnectionTestOutcome.KeyRejected,
                EngineUnavailableReason.ModelNotAvailable => ConnectionTestOutcome.ModelNotAvailable,
                EngineUnavailableReason.RateLimited => ConnectionTestOutcome.RateLimited,
                _ => ConnectionTestOutcome.Unreachable,
            };
        }
    }

    /// <summary>The SDK's own limit for one HTTP call; the gateway's 120 s per attempt bounds the call with its retries.</summary>
    internal static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(120);

    /// <summary>A failure by reason: 401/403 the key, 404 the model, 429 the rate limit, anything else unreachable.</summary>
    internal static EngineUnavailableReason ReasonOf(Exception failure) => failure switch
    {
        AnthropicUnauthorizedException or AnthropicForbiddenException => EngineUnavailableReason.KeyRejected,
        AnthropicNotFoundException => EngineUnavailableReason.ModelNotAvailable,
        AnthropicRateLimitException => EngineUnavailableReason.RateLimited,
        OperationCanceledException { InnerException: TimeoutException } => EngineUnavailableReason.TimeLimit,
        _ => EngineUnavailableReason.Unreachable,
    };

    private AnthropicClient ClientFor(ProviderApiKey key, int maxRetries, TimeSpan timeout) => new()
    {
        ApiKey = key.Reveal(),
        BaseUrl = ProductionBaseUrl.ToString().TrimEnd('/'),
        HttpClient = httpClients.CreateClient(HttpClientName),
        MaxRetries = maxRetries,
        Timeout = timeout,
        OpenTelemetry = false,
    };

    /// <summary>Rewraps every provider failure as an <see cref="EngineProviderException"/>: the reason, nothing of the SDK's message.</summary>
    private sealed class ProviderFailureChatClient(IChatClient inner) : DelegatingChatClient(inner)
    {
        public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            try
            {
                return await base.GetResponseAsync(messages, options, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The caller's or the gateway's limit: a plain cancellation, without the SDK's exception.
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception failure) when (failure is not EngineProviderException)
            {
                throw new EngineProviderException(ReasonOf(failure));
            }
        }

        public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The gateway reads whole answers only (spec 0013, Out of scope: streaming).");
    }
}
