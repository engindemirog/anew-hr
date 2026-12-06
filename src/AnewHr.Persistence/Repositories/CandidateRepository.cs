using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Configurations;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

internal sealed class CandidateRepository(AnewHrDbContext context) : ICandidateRepository
{
    public void Add(Candidate candidate) => context.Candidates.Add(candidate);

    public Task<Candidate?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.Candidates.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Candidate>> ListAsync(CancellationToken cancellationToken) =>
        await context.Candidates.AsNoTracking()
            .OrderByDescending(c => c.Number) // newest first by business number, deterministic
            .Take(ICandidateRepository.ListLimit)
            .ToListAsync(cancellationToken);

    public uint VersionOf(Candidate candidate) => context.Entry(candidate).Property<uint>(CandidateConfiguration.Version).CurrentValue;

    /// <summary>Read through the record's own log, the one persistence type that touches the records (plan 0022, A-6).</summary>
    public Task<bool> CreatedByImportAsync(Guid candidateId, CancellationToken cancellationToken) =>
        new CandidateChangeLog(context).CreatedByImportAsync(candidateId, cancellationToken);
}
