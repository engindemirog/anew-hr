namespace AnewHr.Domain.Engine;

/// <summary>
/// The language-model providers an organization can set up (spec 0013, Clarify, Providers and models). A fixed
/// list, so the engine version stamped on a result names a provider the product was built and checked against;
/// others follow as additions (backlog B-75). Stored by name.
/// </summary>
public enum EngineProvider
{
    Anthropic,
}
