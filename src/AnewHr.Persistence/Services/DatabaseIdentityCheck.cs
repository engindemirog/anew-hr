using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace AnewHr.Persistence.Services;

/// <summary>
/// Fail closed at start (spec 0012, AC-8; ADR-0003): on the product's own connection, one catalog query lists
/// every way its identity holds more than data rights. Any cause refuses the start, naming the causes and the
/// role, never the connection string. An unreachable database is skipped with a warning, so the product
/// still starts degraded as before (spec 0001, AC-2); the next start checks again (backlog B-71).
/// </summary>
public static partial class DatabaseIdentityCheck
{
    /// <summary>How long the check waits for a connection before it treats the database as unreachable.</summary>
    public static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(5);

    public const string Superuser = "superuser";
    public const string CreateRoleOrDatabase = "create-role-or-database";
    public const string MemberOfRole = "member-of-role";
    public const string OwnsObjects = "owns-objects";
    public const string CanCreateInSchema = "can-create-in-schema";
    public const string IsMigrationIdentity = "is-migration-identity";
    public const string AppendOnlyWritable = "append-only-writable";
    public const string StructuralRights = "structural-rights";

    public static async Task EnsureLeastPrivilegeAsync(IConfiguration configuration, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(typeof(DatabaseIdentityCheck));
        string? application = configuration.GetConnectionString(PersistenceServiceRegistration.ConnectionStringName);
        string? owner = configuration.GetConnectionString(PersistenceServiceRegistration.MigrationsConnectionStringName);

        NpgsqlConnection connection;
        string? ownerRole;
        try
        {
            ownerRole = string.IsNullOrWhiteSpace(owner) ? null : new NpgsqlConnectionStringBuilder(owner).Username;
            connection = new NpgsqlConnection(application);
        }
        catch (ArgumentException exception)
        {
            // A malformed setting: the product cannot reach its database and starts degraded, as before.
            LogSkipped(logger, exception.GetType().Name);
            return;
        }

        await using (connection)
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limit.CancelAfter(ConnectLimit);
                await connection.OpenAsync(limit.Token);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested && IsUnreachable(exception))
            {
                LogSkipped(logger, exception.GetType().Name);
                return;
            }

            (string role, string[] causes) = await ReadCausesAsync(connection, ownerRole, cancellationToken);
            if (causes.Length > 0)
            {
                throw new DatabaseIdentityException(
                    $"Refusing to start: the database identity '{role}' holds more than data rights ({string.Join(", ", causes)}). " +
                    $"Connect ConnectionStrings:{PersistenceServiceRegistration.ConnectionStringName} as the application identity (docs/security.md, Database identities).");
            }

            LogChecked(logger, role);
        }
    }

    private static bool IsUnreachable(Exception exception) =>
        exception is NpgsqlException or SocketException or TimeoutException or OperationCanceledException or InvalidOperationException;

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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database identity check skipped: the database is unreachable ({ExceptionType}); the next start checks again")]
    private static partial void LogSkipped(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database identity check passed: '{Role}' holds data rights only")]
    private static partial void LogChecked(ILogger logger, string role);
}
