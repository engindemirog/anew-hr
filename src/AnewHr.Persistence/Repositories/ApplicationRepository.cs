using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Applications;
using AnewHr.Domain.Recruiting;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// Applications (spec 0010). The two raw statements write the tenant explicitly (A7; Known traps: raw SQL
/// passes no query filter) and run only inside the adding transaction.
/// </summary>
internal sealed class ApplicationRepository(AnewHrDbContext context) : IApplicationRepository
{
    public async Task<PositionStatus?> ShareLockPositionAsync(Guid positionId, CancellationToken cancellationToken)
    {
        RequireTransaction();

        // FOR SHARE: a close (an UPDATE) waits for it; a waiting share lock re-reads the committed row, so a close
        // committed meanwhile is seen. It leaves xmin, the position's version, as it is (plan 0010, Risks).
        List<string> status = await context.Database.SqlQuery<string>(
            $"""SELECT status AS "Value" FROM positions WHERE id = {positionId} AND tenant_id = {context.CurrentTenantId} FOR SHARE""")
            .ToListAsync(cancellationToken);
        return status.Count == 0 ? null : Enum.Parse<PositionStatus>(status[0]);
    }

    public async Task<bool> AddIfAbsentAsync(JobApplication application, CancellationToken cancellationToken)
    {
        RequireTransaction();
        if (application.TenantId != context.CurrentTenantId)
        {
            throw new InvalidOperationException("An application is only added inside the signed-in person's organization.");
        }

        // The unique index (tenant, candidate, position) decides: a second identical add waits for the first and
        // then inserts nothing (AC-6). Every other constraint still fails loudly as an error.
        List<Guid> inserted = await context.Database.SqlQuery<Guid>($"""
            INSERT INTO applications (id, tenant_id, candidate_id, position_id, stage, masked, applied_at, created_by_user_id)
            VALUES ({application.Id}, {application.TenantId}, {application.CandidateId}, {application.PositionId}, {application.Stage.ToString()}, {application.Masked}, {application.AppliedAt.ToUniversalTime()}, {application.CreatedByUserId})
            ON CONFLICT (tenant_id, candidate_id, position_id) DO NOTHING
            RETURNING id AS "Value"
            """).ToListAsync(cancellationToken);
        return inserted.Count == 1;
    }

    public void Add(JobApplication application)
    {
        if (application.TenantId != context.CurrentTenantId)
        {
            throw new InvalidOperationException("An application is only added inside the signed-in person's organization.");
        }

        context.Applications.Add(application);
    }

    public Task<int> CountForPositionAsync(Guid positionId, CancellationToken cancellationToken) =>
        context.Applications.CountAsync(a => a.PositionId == positionId, cancellationToken);

    public async Task<IReadOnlyList<MaskedApplicationView>> ListMaskedForPositionAsync(Guid positionId, CancellationToken cancellationToken) =>
        await (from application in context.Applications.AsNoTracking()
               join candidate in context.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
               where application.PositionId == positionId
               orderby application.AppliedAt descending, application.Id descending
               // Only the business id is read from the candidate: no name or contact data leaves the database (S2).
               select new MaskedApplicationView(application.Id, candidate.BusinessId, application.Stage, application.Masked, application.AppliedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CandidateApplication>> ListForCandidateAsync(Guid candidateId, CancellationToken cancellationToken) =>
        await (from application in context.Applications.AsNoTracking()
               join position in context.Positions.AsNoTracking() on application.PositionId equals position.Id
               where application.CandidateId == candidateId
               orderby application.AppliedAt descending, application.Id descending
               select new CandidateApplication(application.Id, position.Id, position.BusinessId, position.Title, application.Stage, application.AppliedAt))
            .ToListAsync(cancellationToken);

    private void RequireTransaction()
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("An application is only added inside the adding transaction.");
        }
    }
}
