using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of integration key changes (spec 0023, AC-2; S6). It can only grow.</summary>
public interface IIntegrationKeyChangeLog
{
    void Append(IntegrationKeyChangeRecord record);
}
