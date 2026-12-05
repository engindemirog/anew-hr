namespace AnewHr.Domain.Engine;

/// <summary>
/// The models the product offers per provider (spec 0013, Clarify, Providers and models): a fixed list, never a
/// free-text model name, the first being the default. A cheaper model is added only after an evaluation shows it
/// holds the evidence quality (backlog B-79). Adding a model needs no migration: the database checks the shape of
/// a model id, this catalogue checks that it is offered.
/// </summary>
public static class EngineModelCatalogue
{
    public const string ClaudeOpus55 = "claude-opus-5-5";
    public const string ClaudeSonnet55 = "claude-sonnet-5-5";

    /// <summary>The longest model id a set-up or an audit entry holds.</summary>
    public const int ModelMaxLength = 64;

    private static readonly IReadOnlyDictionary<EngineProvider, IReadOnlyList<string>> Offered = new Dictionary<EngineProvider, IReadOnlyList<string>>
    {
        [EngineProvider.Anthropic] = [ClaudeOpus55, ClaudeSonnet55],
    };

    public static IReadOnlyList<EngineProvider> Providers { get; } = Enum.GetValues<EngineProvider>();

    public static IReadOnlyList<string> ModelsOf(EngineProvider provider) => Offered[provider];

    public static string DefaultModelOf(EngineProvider provider) => Offered[provider][0];

    public static bool Offers(EngineProvider provider, string? model) =>
        model is not null && Offered.TryGetValue(provider, out IReadOnlyList<string>? models) && models.Contains(model, StringComparer.Ordinal);
}
