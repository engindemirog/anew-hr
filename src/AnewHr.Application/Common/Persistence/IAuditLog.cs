using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// The organization's audit log (spec 0011, BR-08, S6): it can only grow. Nothing changes or removes an entry.
/// <list type="bullet">
/// <item>A decision on an application appends its entry and rationale together, saved in the transaction of the
/// decision (spec 0011). Only the pipeline's write path does (NoSilentStageChangeTests). Spec 0020: a forward move
/// with its move reason and no note appends no rationale (<c>null</c>); every other decision needs one.</item>
/// <item>An engine call or an engine provider set-up change appends its entry and its engine details (spec 0013). Only
/// the engine gateway and the set-up's commands do (NoSilentStageChangeTests, amended by plan 0013).</item>
/// <item>An export of a position's applications appends its entry and its counts (spec 0021), saved before the file
/// is sent. Only the export's handler does (NoSilentStageChangeTests, amended by plan 0021, A-3).</item>
/// <item>An import of candidates appends its entry and its count (spec 0022), saved in the transaction that creates
/// the candidates. Only the import's handler does (NoSilentStageChangeTests, amended by plan 0022, A-2).</item>
/// </list>
/// Each overload refuses the others' actions.
/// </summary>
public interface IAuditLog
{
    void Append(AuditLogEntry entry, AuditRationale? rationale);

    void Append(AuditLogEntry entry, AuditEngineDetail detail);

    void Append(AuditLogEntry entry, AuditExportDetail detail);

    void Append(AuditLogEntry entry, AuditImportDetail detail);
}
