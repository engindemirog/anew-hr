using AnewHr.Domain.Common;

namespace AnewHr.Domain.Audit;

/// <summary>
/// The rationale a person wrote for an audit log entry (spec 0011, Clarify, Rationale): user content (BR-12c),
/// kept beside the entry and linked to it, never inside it, so the entry holds no free text. Append-only like the
/// entry (the database refuses UPDATE, DELETE and TRUNCATE); what anonymization may do to it is backlog B-66.
/// Surrounding white space is dropped; everything between is kept exactly as written, line breaks included.
/// It never reaches a log line.
/// </summary>
public sealed class AuditRationale : ITenantOwned
{
    /// <summary>The fewest characters after trimming: keeps "ok" and "." out (spec 0011, Requirement 2).</summary>
    public const int MinLength = 10;

    public const int MaxLength = 1000;

    private AuditRationale()
    {
    }

    public AuditRationale(Guid auditEntryId, Guid tenantId, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string trimmed = text.Trim();
        if (trimmed.Length is < MinLength or > MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(text), "A rationale is 10 to 1000 characters after trimming; the validator refuses it first.");
        }

        AuditEntryId = auditEntryId;
        TenantId = tenantId;
        Text = trimmed;
    }

    public Guid AuditEntryId { get; }

    public Guid TenantId { get; }

    public string Text { get; } = string.Empty;

    /// <summary>User content: the text form names the entry only (it may reach a log line).</summary>
    public override string ToString() => $"{nameof(AuditRationale)} {{ AuditEntryId = {AuditEntryId} }}";
}
