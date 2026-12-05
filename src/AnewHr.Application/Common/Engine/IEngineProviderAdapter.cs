using AnewHr.Domain.Engine;
using Microsoft.Extensions.AI;

namespace AnewHr.Application.Common.Engine;

/// <summary>
/// One provider behind the gateway (spec 0013): implemented in <c>AnewHr.Infrastructure.Engine</c>, the only place a
/// provider SDK is used (A3). Its chat client turns every provider failure into an <see cref="EngineProviderException"/>
/// that carries the reason only — never the SDK's message, which can echo request details — and sends no telemetry.
/// </summary>
public interface IEngineProviderAdapter
{
    EngineProvider Provider { get; }

    /// <summary>
    /// A client for one call of the gateway, with the provider's quick retries for passing failures (unreachable,
    /// rate limited: at most two) and none for the others. Only the gateway asks for one (A9).
    /// </summary>
    IChatClient CreateChatClient(string model, ProviderApiKey key);

    /// <summary>
    /// Asks the provider whether the key works and the model is available, sending no prompt and no organization data
    /// (spec 0013, Clarify, Connection test): one try, at most 15 seconds.
    /// </summary>
    Task<ConnectionTestOutcome> TestConnectionAsync(string model, ProviderApiKey key, CancellationToken cancellationToken);
}

/// <summary>A provider failure, by reason only: no message, no inner exception, so nothing of the request is carried on (S7).</summary>
public sealed class EngineProviderException(EngineUnavailableReason reason) : Exception($"Engine provider failure: {reason}.")
{
    public EngineUnavailableReason Reason { get; } = reason;
}
