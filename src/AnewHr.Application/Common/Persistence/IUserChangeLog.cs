using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of changes to users (spec 0005, Requirement 9; S6). It can only grow.</summary>
public interface IUserChangeLog
{
    void Append(UserChangeRecord record);
}
