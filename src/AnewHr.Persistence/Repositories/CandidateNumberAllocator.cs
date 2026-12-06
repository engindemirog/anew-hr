using AnewHr.Application.Common.Persistence;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// One atomic statement per number (spec 0010, AC-2; the 0008 pattern; Known traps: no read-modify-write). The
/// upsert takes the row lock of the organization's counter and holds it until the creating transaction ends:
/// parallel creators wait in turn, and a rollback gives the number back. The tenant is written into the
/// statement, since raw SQL passes no query filter.
/// </summary>
internal sealed class CandidateNumberAllocator(AnewHrDbContext context) : ICandidateNumberAllocator
{
    public async Task<int> NextAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A candidate number is only taken inside the creating transaction.");
        }

        // ToListAsync without further operators: EF runs the statement as written, uncomposed.
        List<int> next = await context.Database.SqlQuery<int>($"""
            INSERT INTO candidate_number_counters (tenant_id, last_number)
            VALUES ({tenantId}, 1)
            ON CONFLICT (tenant_id) DO UPDATE SET last_number = candidate_number_counters.last_number + 1
            RETURNING last_number AS "Value"
            """).ToListAsync(cancellationToken);
        return next.Single();
    }

    public async Task<int> ReserveAsync(Guid tenantId, int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Candidate numbers are only taken inside the creating transaction.");
        }

        List<int> first = await context.Database.SqlQuery<int>($"""
            INSERT INTO candidate_number_counters (tenant_id, last_number)
            VALUES ({tenantId}, {count})
            ON CONFLICT (tenant_id) DO UPDATE SET last_number = candidate_number_counters.last_number + {count}
            RETURNING last_number - {count} + 1 AS "Value"
            """).ToListAsync(cancellationToken);
        return first.Single();
    }
}
