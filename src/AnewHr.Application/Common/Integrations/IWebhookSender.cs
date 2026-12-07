using AnewHr.Domain.Integrations;

namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// One prepared delivery attempt (spec 0024, AC-4): the address as stored, the three header values and the body bytes.
/// Its text form names nothing of them (the address's query string, the signature and the body stay out of every log).
/// </summary>
public sealed record WebhookRequest(WebhookAddress Address, Guid EventId, long Timestamp, string Signature, ReadOnlyMemory<byte> Body)
{
    public const string EventIdHeader = "Anew-Webhook-Id";
    public const string TimestampHeader = "Anew-Webhook-Timestamp";
    public const string SignatureHeader = "Anew-Webhook-Signature";

    public override string ToString() => $"{nameof(WebhookRequest)} {{ EventId = {EventId} }}";
}

/// <summary>How the attempt ended, the answer's status code when there was one, and how long it took.</summary>
public sealed record WebhookSendResult(WebhookOutcome Outcome, int? StatusCode, int DurationMs);

/// <summary>
/// Sends one webhook request (spec 0024, Clarify, Delivery; AC-2, AC-5): resolves and checks the host again, connects to
/// the checked address, follows no redirect, uses no proxy, waits at most 10 seconds (connecting at most 5) and never
/// reads the answer's body. It never throws for the receiver's behaviour: every failure is an outcome.
/// </summary>
public interface IWebhookSender
{
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    Task<WebhookSendResult> SendAsync(WebhookRequest request, CancellationToken cancellationToken);
}
