using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AnewHr.Persistence.Repositories;

internal sealed class UnitOfWork(AnewHrDbContext context) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException(ConflictException.Concurrent);
        }
    }
}
