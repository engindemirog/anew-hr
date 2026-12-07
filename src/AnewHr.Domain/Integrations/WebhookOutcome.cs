namespace AnewHr.Domain.Integrations;

/// <summary>How one delivery attempt ended (spec 0024, Clarify, Delivery; AC-5). Only the status code is kept of an answer.</summary>
public enum WebhookOutcome
{
    /// <summary>A <c>2xx</c> answer.</summary>
    Delivered,

    /// <summary>Any other status but a redirect: its code is kept.</summary>
    HttpStatus,

    /// <summary>No answer within 10 seconds (connecting at most 5 of them).</summary>
    TimedOut,

    /// <summary>No connection could be made.</summary>
    ConnectionFailed,

    /// <summary>The TLS handshake failed (an untrusted or wrong certificate among others).</summary>
    TlsFailed,

    /// <summary>The host resolved to an address that is not a public internet address (or did not resolve) at the attempt.</summary>
    AddressNotAllowed,

    /// <summary>A <c>3xx</c> answer: no redirect is followed; its code is kept.</summary>
    RedirectNotFollowed,

    /// <summary>The body would exceed 16 KB: nothing was sent, and the delivery is <i>Failed</i> at once.</summary>
    BodyTooLarge,

    /// <summary>The stored secret did not open (altered in the database): nothing was sent, and the delivery is <i>Failed</i> at once.</summary>
    SecretUnreadable,
}
