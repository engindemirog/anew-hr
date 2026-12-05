using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of CV changes (spec 0015, Requirement 9; S6). It can only grow.</summary>
public interface ICandidateCvLog
{
    void Append(CandidateCvRecord record);
}
