using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AnewHr.Persistence.Services;

/// <summary>
/// The migration run (spec 0012, ADR-0003): pending migrations, then the application identity's rights,
/// both as the owner identity of <c>ConnectionStrings:AnewHrMigrations</c> through a context of its own,
/// never the application's connection. Two entry points, one path: at start-up (a failure is logged and the
/// app keeps running, so the status endpoint can still report the database as unreachable, spec 0001 AC-2),
/// and the migrate-only run, which reports success or failure as its exit code.
/// </summary>
public static partial class DatabaseMigrator
{
    public const string MigrateOnStartupKey = "Database:MigrateOnStartup";

    public static async Task MigrateOnStartupAsync(IConfiguration configuration, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(typeof(DatabaseMigrator));
        string? owner = configuration.GetConnectionString(PersistenceServiceRegistration.MigrationsConnectionStringName);
        if (string.IsNullOrWhiteSpace(owner))
        {
            LogMigrationSkipped(logger, PersistenceServiceRegistration.MigrationsConnectionStringName);
            return;
        }

        try
        {
            await MigrateAndGrantAsync(configuration, owner, cancellationToken);
            LogMigrated(logger);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogMigrationFailed(logger, Describe(exception));
        }
    }

    /// <summary>Applies migrations and rights, then returns the process exit code: 0 on success, 1 otherwise.</summary>
    public static async Task<int> RunMigrateOnlyAsync(IConfiguration configuration, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        ILogger logger = loggerFactory.CreateLogger(typeof(DatabaseMigrator));
        string? owner = configuration.GetConnectionString(PersistenceServiceRegistration.MigrationsConnectionStringName);
        if (string.IsNullOrWhiteSpace(owner))
        {
            LogMigrateOnlyFailed(logger, $"ConnectionStrings:{PersistenceServiceRegistration.MigrationsConnectionStringName} is not set");
            return 1;
        }

        try
        {
            await MigrateAndGrantAsync(configuration, owner, cancellationToken);
            LogMigrated(logger);
            return 0;
        }
        catch (Exception exception)
        {
            LogMigrateOnlyFailed(logger, Describe(exception));
            return 1;
        }
    }

    private static async Task MigrateAndGrantAsync(IConfiguration configuration, string ownerConnectionString, CancellationToken cancellationToken)
    {
        // Unpooled: every owner connection closes with the run, so none idles in the serving process (VERIFY round 1, Info-1).
        ownerConnectionString = new NpgsqlConnectionStringBuilder(ownerConnectionString) { Pooling = false }.ConnectionString;

        // Resolved first: a misnamed application identity fails before anything changes.
        string appRole = DatabaseRights.ResolveAppRole(configuration, new NpgsqlConnectionStringBuilder(ownerConnectionString).Username);

        DbContextOptions<AnewHrDbContext> options = new DbContextOptionsBuilder<AnewHrDbContext>()
            .UseNpgsql(ownerConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var context = new AnewHrDbContext(options, new NobodySignedIn()))
        {
            await context.Database.MigrateAsync(cancellationToken);
        }

        await using var owner = new NpgsqlConnection(ownerConnectionString);
        await owner.OpenAsync(cancellationToken);
        await DatabaseRights.ApplyAsync(owner, appRole, cancellationToken);
    }

    /// <summary>
    /// What a log line may say about a failure: the database's own error code and text, a message this code
    /// wrote, or else the exception types only. Never an exception's free text, which may quote a connection string.
    /// </summary>
    internal static string Describe(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case PostgresException postgres:
                    return $"{postgres.SqlState}: {postgres.MessageText}";
                case DatabaseIdentityException identity:
                    return identity.Message;
            }
        }

        return exception.InnerException is null ? exception.GetType().Name : $"{exception.GetType().Name} ({exception.InnerException.GetType().Name})";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database migration skipped: ConnectionStrings:{Setting} (the owner identity) is not set")]
    private static partial void LogMigrationSkipped(ILogger logger, string setting);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database migrations and the application identity's rights are applied")]
    private static partial void LogMigrated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Database migration failed: {Failure}; the app runs degraded")]
    private static partial void LogMigrationFailed(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Error, Message = "Migrate-only run failed: {Failure}")]
    private static partial void LogMigrateOnlyFailed(ILogger logger, string failure);

    private sealed class NobodySignedIn : ICurrentUser
    {
        public bool IsAuthenticated => false;

        public Guid? UserId => null;

        public Guid? TenantId => null;

        public Guid? SessionId => null;

        public Role? Role => null;
    }
}
