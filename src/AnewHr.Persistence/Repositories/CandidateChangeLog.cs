using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Repositories;

/// <summary>Only appends; the record is saved with the change it describes, in the same unit of work (S6).</summary>
internal sealed class CandidateChangeLog(AnewHrDbContext context) : ICandidateChangeLog
{
    public void Append(CandidateChangeRecord record) => context.CandidateChangeRecords.Add(record);
}
