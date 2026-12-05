namespace AnewHr.Application.Common.Engine;

/// <summary>
/// How much reasoning a task asks of the model (review round 1 of spec 0014, M-1), in the product's own words: the
/// gateway maps it onto the provider's setting, so no task depends on a provider SDK or Microsoft.Extensions.AI (A9).
/// </summary>
public enum EngineEffort
{
    /// <summary>Nothing is sent: the model's own default.</summary>
    ProviderDefault,
    Low,
    Medium,
    High,
}
