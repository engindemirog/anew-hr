using AnewHr.Application.Common.Services;
using AnewHr.Persistence.Contexts;

namespace AnewHr.Persistence.Services;

public sealed class DatabaseHealthProbe(AnewHrDbContext context) : IDatabaseHealthProbe
{
    public Task<bool> CanConnectAsync(CancellationToken cancellationToken) =>
        context.Database.CanConnectAsync(cancellationToken);
}
