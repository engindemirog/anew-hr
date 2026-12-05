namespace AnewHr.Domain.Audit;

/// <summary>
/// What an audit log entry records (spec 0011, BR-08). Unmasks and engine calls append their own actions in
/// their specs (backlog B-59, B-47). Stored by name.
/// </summary>
public enum AuditAction
{
    ApplicationMoved,
    ApplicationArchived,
    ApplicationRestored,
}
