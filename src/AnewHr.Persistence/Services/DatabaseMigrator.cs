using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnewHr.Persistence.Services;

/// <summary>
/// Applies pending migrations at start-up (self-host simplicity). A failure is logged and the app
/// keeps running, so the status endpoint can still report the database as unreachable (spec 0001, AC-2).
/// </summary>
public static partial class DatabaseMigrator
{
    public const string MigrateOnStartupKey = "Database:MigrateOnStartup";

    public static async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        using IServiceScope scope = services.CreateScope();
        ILogger logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseMigrator));
        try
        {
            await scope.ServiceProvider.GetRequiredService<AnewHrDbContext>().Database.MigrateAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogMigrationFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Database migration failed with {ExceptionType}; the app runs degraded")]
    private static partial void LogMigrationFailed(ILogger logger, string exceptionType);
}
