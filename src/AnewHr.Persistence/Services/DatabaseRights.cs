using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace AnewHr.Persistence.Services;

/// <summary>
/// The application identity's rights (spec 0012, ADR-0003), applied by the owner identity after every
/// migration run, outside the migration history. Read, add, change and remove on ordinary tables; read and
/// add only on append-only tables (those carrying a trigger named <c>&lt;table&gt;_append_only</c>); use of
/// sequences; nothing on the migration history; no right to empty, reference or put a trigger on any table;
/// no right to create in the schema. Default rights make a table the owner adds later usable at once.
/// Every statement is idempotent: a second run leaves every right as it was.
/// </summary>
public static partial class DatabaseRights
{
    public const string AppRoleKey = "Database:AppRole";

    /// <summary>The name an append-only table's row trigger carries: <c>&lt;table&gt;_append_only</c>.</summary>
    public const string AppendOnlyTriggerSuffix = "_append_only";

    /// <summary>
    /// The application identity: <c>Database:AppRole</c> when set, else the user of the application's connection
    /// setting. Refused when missing, not a plain lower-case role name, or the owner identity itself.
    /// </summary>
    public static string ResolveAppRole(IConfiguration configuration, string? ownerRole)
    {
        string? role = configuration[AppRoleKey];
        if (string.IsNullOrWhiteSpace(role))
        {
            string? application = configuration.GetConnectionString(PersistenceServiceRegistration.ConnectionStringName);
            role = string.IsNullOrWhiteSpace(application) ? null : new NpgsqlConnectionStringBuilder(application).Username;
        }

        if (string.IsNullOrWhiteSpace(role))
        {
            throw new DatabaseIdentityException(
                $"The application database identity is not configured: set ConnectionStrings:{PersistenceServiceRegistration.ConnectionStringName} or {AppRoleKey}.");
        }

        if (!RoleName().IsMatch(role))
        {
            // The refused value is not repeated: whatever was typed there stays out of the log.
            throw new DatabaseIdentityException(
                "The application database identity's name is refused: use lower-case letters, digits and underscores, at most 63, not starting with a digit.");
        }

        if (string.Equals(role, ownerRole, StringComparison.Ordinal))
        {
            throw new DatabaseIdentityException(
                $"The application database identity must not be the owner identity of ConnectionStrings:{PersistenceServiceRegistration.MigrationsConnectionStringName}.");
        }

        return role;
    }

    /// <summary>Applies the rights in one transaction on an open owner connection.</summary>
    internal static async Task ApplyAsync(NpgsqlConnection owner, string appRole, CancellationToken cancellationToken)
    {
        await using NpgsqlTransaction transaction = await owner.BeginTransactionAsync(cancellationToken);

        // The name travels as a parameter into a transaction-local setting; the DO block reads it back and
        // quotes it with %I. No statement is built by concatenating configuration.
        await using (var resolve = new NpgsqlCommand(
            "SELECT set_config('anewhr.app_role', @role, true), EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @role), current_user = @role",
            owner,
            transaction))
        {
            resolve.Parameters.AddWithValue("role", appRole);
            await using NpgsqlDataReader reader = await resolve.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            if (!reader.GetBoolean(1))
            {
                throw new DatabaseIdentityException(
                    $"The application database identity '{appRole}' does not exist: create it once as described in docs/security.md (Database identities).");
            }

            if (reader.GetBoolean(2))
            {
                throw new DatabaseIdentityException(
                    $"The application database identity '{appRole}' is the identity running the migration: they must be two logins.");
            }
        }

        await using (var grant = new NpgsqlCommand(GrantSql, owner, transaction))
        {
            await grant.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private const string GrantSql =
        """
        DO $rights$
        DECLARE
            app text := current_setting('anewhr.app_role');
            append_only record;
        BEGIN
            EXECUTE format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), app);
            EXECUTE format('GRANT USAGE ON SCHEMA public TO %I', app);
            REVOKE CREATE ON SCHEMA public FROM PUBLIC;
            EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO %I', app);
            EXECUTE format('REVOKE TRUNCATE, REFERENCES, TRIGGER ON ALL TABLES IN SCHEMA public FROM %I', app);
            EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO %I', app);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO %I', app);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO %I', app);
            FOR append_only IN
                SELECT c.relname
                FROM pg_trigger t
                JOIN pg_class c ON c.oid = t.tgrelid
                WHERE c.relnamespace = 'public'::regnamespace
                  AND NOT t.tgisinternal
                  AND t.tgname = c.relname || '_append_only'
            LOOP
                EXECUTE format('REVOKE UPDATE, DELETE, TRUNCATE ON public.%I FROM %I', append_only.relname, app);
            END LOOP;
            EXECUTE format('REVOKE ALL ON public.%I FROM %I', '__EFMigrationsHistory', app);
        END
        $rights$;
        """;

    // \z, not $: $ also matches before a trailing newline (review round 1, I-1).
    [GeneratedRegex(@"^[a-z_][a-z0-9_]{0,62}\z")]
    private static partial Regex RoleName();
}
