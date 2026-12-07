namespace AnewHr.Domain.Integrations;

/// <summary>The two events a webhook endpoint may receive (spec 0024, Clarify, Events); nothing else sends one (B-190).</summary>
public enum WebhookEventType
{
    /// <summary><c>application.created</c>: an application was added to a position, by hand or by a CSV import.</summary>
    ApplicationCreated,

    /// <summary><c>application.stage_changed</c>: an application moved one stage forward or back, alone or in a bulk move.</summary>
    ApplicationStageChanged,
}

public static class WebhookEventTypes
{
    /// <summary>The type's name on the wire (spec 0024, AC-4): fixed, never translated.</summary>
    public static string WireName(this WebhookEventType type) => type switch
    {
        WebhookEventType.ApplicationCreated => "application.created",
        WebhookEventType.ApplicationStageChanged => "application.stage_changed",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
