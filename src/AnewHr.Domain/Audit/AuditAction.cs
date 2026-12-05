namespace AnewHr.Domain.Audit;

/// <summary>
/// What an audit log entry records (spec 0011, BR-08). The three application decisions (spec 0011) and, since spec
/// 0013, an engine call and the four changes of an engine provider set-up. Unmasks append their own (backlog B-59).
/// Stored by name.
/// </summary>
public enum AuditAction
{
    ApplicationMoved,
    ApplicationArchived,
    ApplicationRestored,
    EngineCalled,
    EngineProviderSaved,
    EngineModelChanged,
    EngineKeyReplaced,
    EngineProviderRemoved,
}

public static class AuditActions
{
    /// <summary>The decisions on an application (spec 0011): an entry about an application, with its rationale.</summary>
    public static bool IsApplicationDecision(this AuditAction action) =>
        action is AuditAction.ApplicationMoved or AuditAction.ApplicationArchived or AuditAction.ApplicationRestored;

    /// <summary>The engine's actions (spec 0013): an entry with an <see cref="AuditEngineDetail"/> and no application.</summary>
    public static bool IsEngineAction(this AuditAction action) => !action.IsApplicationDecision();
}
