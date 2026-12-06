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

    /// <summary>
    /// The expressions are those of the migration's indexes (ix_candidates_tenant_lower_email,
    /// ix_candidates_tenant_phone_digits); the tenant is written into the statement (raw SQL passes no query filter).
    /// <c>lower(email COLLATE "C")</c> folds A–Z only, whatever the database's locale: exactly
    /// <see cref="AnewHr.Application.Features.Candidates.Import.EmailKey.Of"/>, so the keys sent and the keys read are
    /// computed by one rule (fix round 1; Known traps: never compare a .NET-folded key with a locale-folded one).
    /// </summary>
    public async Task<(IReadOnlySet<string> EmailKeys, IReadOnlySet<string> PhoneDigits)> MatchContactsAsync(IReadOnlyCollection<string> emailKeys, IReadOnlyCollection<string> phoneDigits, CancellationToken cancellationToken)
    {
        string[] emails = [.. emailKeys];
        string[] phones = [.. phoneDigits];
        if (emails.Length == 0 && phones.Length == 0)
        {
            return (new HashSet<string>(), new HashSet<string>());
        }

        Guid tenantId = context.CurrentTenantId ?? throw new InvalidOperationException("Contacts are matched inside the signed-in person's organization only.");
        // Column names follow the snake-case convention the context maps every result type with.
        List<ContactMatch> found = await context.Database.SqlQuery<ContactMatch>($"""
            SELECT lower(email COLLATE "C") AS email_key, regexp_replace(phone, '[^0-9]', '', 'g') AS phone_digits
            FROM candidates
            WHERE tenant_id = {tenantId}
              AND ((email IS NOT NULL AND lower(email COLLATE "C") = ANY({emails}))
                OR (phone IS NOT NULL AND regexp_replace(phone, '[^0-9]', '', 'g') = ANY({phones})))
            """).ToListAsync(cancellationToken);
        var emailSet = new HashSet<string>(emails, StringComparer.Ordinal);
        var phoneSet = new HashSet<string>(phones, StringComparer.Ordinal);
        return (
            found.Where(f => f.EmailKey is not null && emailSet.Contains(f.EmailKey)).Select(f => f.EmailKey!).ToHashSet(StringComparer.Ordinal),
            found.Where(f => f.PhoneDigits is not null && phoneSet.Contains(f.PhoneDigits)).Select(f => f.PhoneDigits!).ToHashSet(StringComparer.Ordinal));
    }

    private sealed record ContactMatch(string? EmailKey, string? PhoneDigits);
}
