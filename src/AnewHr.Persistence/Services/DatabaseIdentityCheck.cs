using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace AnewHr.Persistence.Services;

/// <summary>
/// Fail closed at start (spec 0012, AC-8; ADR-0003): on the product's own connection, one catalog query lists
/// every way its identity holds more than data rights. Any cause refuses the start, naming the causes and the
/// role, never the connection string. A database that is not ready yet (a transient refusal, a refused or
/// timed-out connection) is tried again for <see cref="DatabaseConnectRetry.Window"/>. The check is skipped,
/// and the product starts degraded as before (spec 0001, AC-2), only when the database stays unreachable for the
/// whole window, or when it refuses the login or the setting is unusable ("cannot connect", logged with its
/// SQLSTATE and server text, never a credential); the next start checks again (backlog B-71).
/// </summary>
public static partial class DatabaseIdentityCheck
{
    public const string Superuser = "superuser";
    public const string CreateRoleOrDatabase = "create-role-or-database";
    public const string MemberOfRole = "member-of-role";
    public const string OwnsObjects = "owns-objects";
    public const string CanCreateInSchema = "can-create-in-schema";
    public const string IsMigrationIdentity = "is-migration-identity";
    public const string AppendOnlyWritable = "append-only-writable";
    public const string StructuralRights = "structural-rights";

    /// <summary>
    /// True when the product may serve (its identity checked, or the check skipped as described above); false when
    /// the start is refused, which is logged once at Critical with the role and the causes (VERIFY round 1, Info-3).
    /// </summary>
    public static async Task<bool> EnsureLeastPrivilegeAsync(
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        DatabaseConnectRetry retry,
        CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(typeof(DatabaseIdentityCheck));
        string? application = configuration.GetConnectionString(PersistenceServiceRegistration.ConnectionStringName);
        string? owner = configuration.GetConnectionString(PersistenceServiceRegistration.MigrationsConnectionStringName);

        string? ownerRole;
        try
        {
            ownerRole = string.IsNullOrWhiteSpace(owner) ? null : new NpgsqlConnectionStringBuilder(owner).Username;
        }
        catch (ArgumentException exception)
        {
            LogCannotConnect(logger, DatabaseMigrator.Describe(exception));
            return true;
        }

        NpgsqlConnection? connection = await OpenAsync(application, retry, logger, cancellationToken);
        if (connection is null)
        {
            return true;
        }

        await using (connection)
        {
            (string role, string[] causes) = await ReadCausesAsync(connection, ownerRole, cancellationToken);
            if (causes.Length > 0)
            {
                LogRefused(logger, role, string.Join(", ", causes), PersistenceServiceRegistration.ConnectionStringName);
                return false;
            }

            LogChecked(logger, role);
            return true;
        }
    }

    /// <summary>An open connection, or null when the check is skipped (the reason is logged).</summary>
    private static async Task<NpgsqlConnection?> OpenAsync(string? application, DatabaseConnectRetry retry, ILogger logger, CancellationToken cancellationToken)
    {
        DateTimeOffset deadline = retry.Clock.GetUtcNow() + retry.Window;
        TimeSpan delay = retry.FirstDelay;
        for (int attempt = 1; ; attempt++)
        {
            NpgsqlConnection? connection = null;
            try
            {
                // Npgsql's own connect timeout bounds the start-up exchange, which the token alone does not end.
                var settings = new NpgsqlConnectionStringBuilder(application);
                int limitSeconds = Math.Max(1, (int)Math.Ceiling(retry.AttemptLimit.TotalSeconds));
                if (settings.Timeout == 0 || settings.Timeout > limitSeconds)
                {
                    settings.Timeout = limitSeconds;
                }

                connection = new NpgsqlConnection(settings.ConnectionString);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limit.CancelAfter(retry.AttemptLimit);
                await connection.OpenAsync(limit.Token);
                return connection;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested && IsTransient(exception))
            {
                await DisposeAsync(connection);
                TimeSpan left = deadline - retry.Clock.GetUtcNow();
                if (left <= TimeSpan.Zero)
                {
                    LogUnreachable(logger, DatabaseMigrator.Describe(exception), attempt);
                    return null;
                }

                TimeSpan wait = delay < left ? delay : left;
                LogNotReady(logger, DatabaseMigrator.Describe(exception), (long)wait.TotalMilliseconds);
                await Task.Delay(wait, retry.Clock, cancellationToken);
                delay = delay * 2 < retry.MaxDelay ? delay * 2 : retry.MaxDelay;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested && IsCannotConnect(exception))
            {
                await DisposeAsync(connection);
                LogCannotConnect(logger, DatabaseMigrator.Describe(exception));
                return null;
            }
        }
    }

    private static async ValueTask DisposeAsync(NpgsqlConnection? connection)
    {
        if (connection is not null)
        {
            await connection.DisposeAsync();
        }
    }

    /// <summary>
    /// The database is not ready yet and may be soon: a connection exception (SQLSTATE class 08), insufficient
    /// resources such as too many connections (class 53), a shutdown or start-up in progress (57P01–57P03), or the
    /// connection refused, reset or timed out on the way.
    /// </summary>
    internal static bool IsTransient(Exception exception) => exception switch
    {
        PostgresException postgres =>
            postgres.SqlState.StartsWith("08", StringComparison.Ordinal)
            || postgres.SqlState.StartsWith("53", StringComparison.Ordinal)
            || postgres.SqlState is "57P01" or "57P02" or "57P03",
        NpgsqlException npgsql => npgsql.IsTransient,
        SocketException or TimeoutException or OperationCanceledException => true,
        _ => false,
    };

    /// <summary>Waiting will not help: the server refused the login or the database (28000, 28P01, 3D000 …), or the setting is unusable.</summary>
    private static bool IsCannotConnect(Exception exception) =>
        exception is NpgsqlException or InvalidOperationException or ArgumentException;


    private static async Task<(string Role, string[] Causes)> ReadCausesAsync(NpgsqlConnection connection, string? ownerRole, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(CausesSql, connection);
        command.Parameters.Add(new NpgsqlParameter("owner", NpgsqlDbType.Text) { Value = (object?)ownerRole ?? DBNull.Value });
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return (reader.GetString(0), reader.GetFieldValue<string[]>(1));
    }

    // Every right is read for current_user, through PUBLIC and inherited memberships alike (has_*_privilege).
    // UPDATE and REFERENCES can be granted per column, so they are read with has_any_column_privilege (review L-2).
    private const string CausesSql =
        """
        SELECT r.rolname::text, array_remove(ARRAY[
            CASE WHEN r.rolsuper THEN 'superuser' END,
            CASE WHEN r.rolcreaterole OR r.rolcreatedb THEN 'create-role-or-database' END,
            CASE WHEN EXISTS (SELECT 1 FROM pg_auth_members m WHERE m.member = r.oid) THEN 'member-of-role' END,
            CASE WHEN EXISTS (SELECT 1 FROM pg_class c WHERE c.relowner = r.oid)
                   OR EXISTS (SELECT 1 FROM pg_namespace n WHERE n.nspowner = r.oid)
                   OR EXISTS (SELECT 1 FROM pg_database d WHERE d.datdba = r.oid)
                   OR EXISTS (SELECT 1 FROM pg_proc p WHERE p.proowner = r.oid)
                   OR EXISTS (SELECT 1 FROM pg_type t WHERE t.typowner = r.oid) THEN 'owns-objects' END,
            CASE WHEN has_database_privilege(current_database(), 'CREATE')
                   OR EXISTS (SELECT 1 FROM pg_namespace n
                              WHERE n.nspname NOT LIKE 'pg\_%' AND n.nspname <> 'information_schema'
                                AND has_schema_privilege(n.oid, 'CREATE')) THEN 'can-create-in-schema' END,
            CASE WHEN r.rolname = @owner THEN 'is-migration-identity' END,
            CASE WHEN EXISTS (SELECT 1 FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid
                              WHERE c.relnamespace = 'public'::regnamespace AND NOT t.tgisinternal
                                AND t.tgname = c.relname || '_append_only'
                                AND (has_any_column_privilege(c.oid, 'UPDATE') OR has_table_privilege(c.oid, 'DELETE')
                                     OR has_table_privilege(c.oid, 'TRUNCATE'))) THEN 'append-only-writable' END,
            CASE WHEN EXISTS (SELECT 1 FROM pg_class c
                              WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p', 'v', 'm', 'f')
                                AND (has_table_privilege(c.oid, 'TRUNCATE') OR has_any_column_privilege(c.oid, 'REFERENCES')
                                     OR has_table_privilege(c.oid, 'TRIGGER'))) THEN 'structural-rights' END
        ], NULL)
        FROM pg_roles r
        WHERE r.rolname = current_user
        """;

    [LoggerMessage(Level = LogLevel.Information, Message = "Database identity check: the database is not ready ({Failure}); trying again in {DelayMilliseconds} ms")]
    private static partial void LogNotReady(ILogger logger, string failure, long delayMilliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database identity check skipped: the database is unreachable ({Failure}) after {Attempts} attempt(s); the product starts degraded and the next start checks again")]
    private static partial void LogUnreachable(ILogger logger, string failure, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Database identity check skipped: cannot connect to the database ({Failure}); the product starts degraded and the next start checks again")]
    private static partial void LogCannotConnect(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database identity check passed: '{Role}' holds data rights only")]
    private static partial void LogChecked(ILogger logger, string role);

    [LoggerMessage(
        Level = LogLevel.Critical,
        Message = "Refusing to start: the database identity '{Role}' holds more than data rights ({Causes}). Connect ConnectionStrings:{Setting} as the application identity (docs/security.md, Database identities)")]
    private static partial void LogRefused(ILogger logger, string role, string causes, string setting);
}
