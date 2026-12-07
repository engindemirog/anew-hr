namespace AnewHr.Domain.Audit;

/// <summary>The changes to an integration key that are put on record (spec 0023, AC-2).</summary>
public enum IntegrationKeyChangeKind
{
    Created,
    Revoked,
}
