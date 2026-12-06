using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Repositories;

/// <summary>Only appends; a record is saved with the change it records, in the same unit of work (spec 0015, S6).</summary>
internal sealed class CandidateCvLog(AnewHrDbContext context) : ICandidateCvLog
{
    public void Append(CandidateCvRecord record) => context.CandidateCvRecords.Add(record);
}
