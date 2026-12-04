using AnewHr.Application.Common.Persistence;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// One atomic statement per number (plan 0008, Risks; Known traps: no read-modify-write). The upsert
/// takes the row lock of the organization's counter for the year and holds it until the creating
/// transaction ends: parallel creators wait in turn, and a rollback gives the number back. The tenant
/// is written into the statement, since raw SQL passes no query filter.
/// </summary>
internal sealed class PositionNumberAllocator(AnewHrDbContext context) : IPositionNumberAllocator
{
    public async Task<int> NextAsync(Guid tenantId, int year, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A position number is only taken inside the creating transaction.");
        }

        // ToListAsync without further operators: EF runs the statement as written, uncomposed.
        List<int> next = await context.Database.SqlQuery<int>($"""
            INSERT INTO position_number_counters (tenant_id, year, last_number)
            VALUES ({tenantId}, {year}, 1)
            ON CONFLICT (tenant_id, year) DO UPDATE SET last_number = position_number_counters.last_number + 1
            RETURNING last_number AS "Value"
            """).ToListAsync(cancellationToken);
        return next.Single();
    }
}
