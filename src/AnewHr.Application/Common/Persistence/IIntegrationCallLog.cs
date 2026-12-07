using AnewHr.Domain.Audit;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of answered integration calls (spec 0023, AC-7; S6). It can only grow.</summary>
public interface IIntegrationCallLog
{
    void Append(IntegrationCallRecord record);
}
