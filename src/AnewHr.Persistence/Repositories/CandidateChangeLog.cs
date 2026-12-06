using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Only appends; the record is saved with the change it describes, in the same unit of work (S6). Spec 0022: it also
/// answers whether a candidate was created by an import, for the candidate repository (plan 0022, A-6).
/// </summary>
internal sealed class CandidateChangeLog(AnewHrDbContext context) : ICandidateChangeLog
{
    public void Append(CandidateChangeRecord record) => context.CandidateChangeRecords.Add(record);

    /// <summary>Whether the candidate's creation record names an import entry (spec 0022): read here, the one type that touches the records (A7 tenant filter).</summary>
    internal Task<bool> CreatedByImportAsync(Guid candidateId, CancellationToken cancellationToken) =>
        context.CandidateChangeRecords.AsNoTracking()
            .AnyAsync(r => r.CandidateId == candidateId && r.Kind == CandidateChangeKind.Created && r.ImportEntryId != null, cancellationToken);
}
