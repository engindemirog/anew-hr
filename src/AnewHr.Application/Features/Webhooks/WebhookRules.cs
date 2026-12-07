using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Integrations;

namespace AnewHr.Application.Features.Webhooks;

/// <summary>The register dialog's field rules and their codes (spec 0024, Clarify, What an endpoint is; AC-1).</summary>
public static class WebhookRules
{
    public const string NameLineBreak = "webhooks.name-line-break";
    public const string EventRequired = "webhooks.event-required";
    public const string EventUnknown = "webhooks.event-unknown";

    /// <summary>The name as stored: trimmed.</summary>
    public static string NameOf(string? name) => (name ?? string.Empty).Trim();

    /// <summary>Counted in code points, as the database's <c>char_length</c> (Known traps, spec 0011).</summary>
    public static bool NameFits(string? name) => NameOf(name).EnumerateRunes().Count() <= WebhookEndpoint.NameMaxLength;

    /// <summary>No line break or other control or separator character that breaks a line.</summary>
    public static bool NameIsOneLine(string? name) =>
        !NameOf(name).Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator);

    /// <summary>Exactly a listed event type's name, case and all.</summary>
    public static bool TryParseEvent(string? value, out WebhookEventType type)
    {
        type = default;
        foreach (WebhookEventType candidate in Enum.GetValues<WebhookEventType>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.Ordinal))
            {
                type = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>Refuses a destination that is not a public internet address or does not resolve (AC-2), before any code is asked.</summary>
    public static async Task RequireAllowedAsync(WebhookDestinations destinations, WebhookAddress address, CancellationToken cancellationToken)
    {
        switch ((await destinations.CheckAsync(address, cancellationToken)).Verdict)
        {
            case DestinationVerdict.HostNotFound:
                throw new WebhookAddressRefusedException(WebhookAddressRefusedException.HostNotFound);
            case DestinationVerdict.NotAllowed:
                throw new WebhookAddressRefusedException(WebhookAddressRefusedException.NotAllowed);
        }
    }

    /// <summary>A status change that did not apply: unknown (404), deleted, or changed meanwhile (409).</summary>
    public static async Task<Exception> RefusalAsync(IWebhookEndpointRepository endpoints, Guid endpointId, CancellationToken cancellationToken) =>
        (await endpoints.FindAsync(endpointId, cancellationToken)) switch
        {
            null => new NotFoundException(),
            { Status: WebhookEndpointStatus.Deleted } => new ConflictException(ConflictException.WebhookDeleted),
            _ => new ConflictException(ConflictException.WebhookAlreadyChanged),
        };
}
