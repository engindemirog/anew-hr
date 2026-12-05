using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of changes to positions' criteria (spec 0009, Requirement 9; S6). It can only grow.</summary>
public interface ICriterionChangeLog
{
    void Append(CriterionChangeRecord record);
}
