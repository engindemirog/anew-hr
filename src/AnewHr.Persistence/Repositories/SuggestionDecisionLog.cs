using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Repositories;

/// <summary>Only appends; a decision is saved with the change it made, in the same unit of work (spec 0014, S6).</summary>
internal sealed class SuggestionDecisionLog(AnewHrDbContext context) : ISuggestionDecisionLog
{
    public void Append(SuggestionDecision decision) => context.SuggestionDecisions.Add(decision);
}
