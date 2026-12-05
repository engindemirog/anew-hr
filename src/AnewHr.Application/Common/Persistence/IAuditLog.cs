using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// The organization's audit log (spec 0011, BR-08, S6): it can only grow. An entry and its rationale are appended
/// together and saved in the transaction of the decision they record. Nothing changes or removes them.
/// </summary>
public interface IAuditLog
{
    void Append(AuditLogEntry entry, AuditRationale rationale);
}
