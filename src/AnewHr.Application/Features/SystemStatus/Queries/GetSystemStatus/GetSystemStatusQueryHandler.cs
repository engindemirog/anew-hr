using AnewHr.Application.Common.Services;
using Microsoft.Extensions.Logging;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.SystemStatus.Queries.GetSystemStatus;

public sealed partial class GetSystemStatusQueryHandler(
    IDatabaseHealthProbe databaseProbe,
    IProductVersionProvider versionProvider,
    TimeProvider timeProvider,
    ILogger<GetSystemStatusQueryHandler> logger)
    : IRequestHandler<GetSystemStatusQuery, GetSystemStatusResponse>
{
    /// <summary>How long the database may take to answer before it counts as unreachable (spec 0001, AC-2).</summary>
    public static readonly TimeSpan DatabaseProbeLimit = TimeSpan.FromSeconds(3);

    public async Task<GetSystemStatusResponse> Handle(GetSystemStatusQuery request, CancellationToken cancellationToken)
    {
        DatabaseState database = await ProbeDatabaseAsync(cancellationToken);
        SystemHealth status = database == DatabaseState.Reachable ? SystemHealth.Healthy : SystemHealth.Degraded;
        return new GetSystemStatusResponse(status, versionProvider.Version, database);
    }

    private async Task<DatabaseState> ProbeDatabaseAsync(CancellationToken cancellationToken)
    {
        using var probeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            bool reachable = await databaseProbe
                .CanConnectAsync(probeCancellation.Token)
                .WaitAsync(DatabaseProbeLimit, timeProvider, cancellationToken);
            return reachable ? DatabaseState.Reachable : DatabaseState.Unreachable;
        }
        catch (TimeoutException)
        {
            await probeCancellation.CancelAsync();
            LogProbeTimedOut(logger, DatabaseProbeLimit.TotalSeconds);
            return DatabaseState.Unreachable;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Never returned to the caller (AC-2): the type is logged, the details stay server-side.
            LogProbeFailed(logger, exception.GetType().Name);
            return DatabaseState.Unreachable;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database probe did not answer within {LimitSeconds} s")]
    private static partial void LogProbeTimedOut(ILogger logger, double limitSeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database probe failed with {ExceptionType}")]
    private static partial void LogProbeFailed(ILogger logger, string exceptionType);
}
