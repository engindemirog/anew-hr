using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Common.Persistence;

/// <summary>The append-only record of decisions on engine suggestions (spec 0014, Requirement 8; BR-10, S6). It can only grow.</summary>
public interface ISuggestionDecisionLog
{
    void Append(SuggestionDecision decision);
}
