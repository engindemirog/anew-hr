using AnewHr.Application.Common.Services;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AnewHr.Persistence.Services;

/// <summary>
/// Opens a connection of its own rather than the request's DbContext connection: when the status
/// handler stops waiting (3 s, spec 0001 AC-2), the abandoned attempt must not be closed by the
/// request scope's disposal while it is still connecting ("Can't close, connection is in state
/// Connecting" — a CI flake found in spec 0002).
/// </summary>
public sealed class DatabaseHealthProbe(AnewHrDbContext context) : IDatabaseHealthProbe
{
    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new NpgsqlConnection(context.Database.GetConnectionString());
            await connection.OpenAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException or System.Net.Sockets.SocketException or TimeoutException)
        {
            return false;
        }
    }
}
