using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of changes to applications (spec 0010, Requirement 9; S6). It can only grow.</summary>
public interface IApplicationChangeLog
{
    void Append(ApplicationChangeRecord record);
}
