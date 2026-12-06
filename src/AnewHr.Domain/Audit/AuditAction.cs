namespace AnewHr.Domain.Audit;

/// <summary>
/// What an audit log entry records (spec 0011, BR-08). The three application decisions (spec 0011) and, since spec
/// 0013, an engine call and the four changes of an engine provider set-up. Since spec 0021, an export of a position's
/// applications; since spec 0022, an import of candidates into a position. Unmasks append their own (backlog B-59). Stored by name.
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
    ApplicationsExported,
    CandidatesImported,
}

public static class AuditActions
{
    /// <summary>The decisions on an application (spec 0011): an entry about an application, with its rationale.</summary>
    public static bool IsApplicationDecision(this AuditAction action) =>
        action is AuditAction.ApplicationMoved or AuditAction.ApplicationArchived or AuditAction.ApplicationRestored;

    /// <summary>
    /// The engine's actions (spec 0013): an entry with an <see cref="AuditEngineDetail"/> and no application. Listed by
    /// name (plan 0021, A-2): a later action is not an engine one by default.
    /// </summary>
    public static bool IsEngineAction(this AuditAction action) =>
        action is AuditAction.EngineCalled or AuditAction.EngineProviderSaved or AuditAction.EngineModelChanged
            or AuditAction.EngineKeyReplaced or AuditAction.EngineProviderRemoved;

    /// <summary>An export of a position's applications (spec 0021): an entry with a position and an <see cref="AuditExportDetail"/>.</summary>
    public static bool IsExport(this AuditAction action) => action is AuditAction.ApplicationsExported;


    /// <summary>An import of candidates from a CSV file (spec 0022): an entry with a position and an <see cref="AuditImportDetail"/>.</summary>
    public static bool IsImport(this AuditAction action) => action is AuditAction.CandidatesImported;

    /// <summary>The entries about a position and nothing of an application: an export (spec 0021) or an import (spec 0022).</summary>
    public static bool IsPositionAction(this AuditAction action) => action.IsExport() || action.IsImport();
}
