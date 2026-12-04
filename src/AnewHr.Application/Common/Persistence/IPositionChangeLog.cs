using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of changes to positions (spec 0008, Requirement 10; S6). It can only grow.</summary>
public interface IPositionChangeLog
{
    void Append(PositionChangeRecord record);
}
