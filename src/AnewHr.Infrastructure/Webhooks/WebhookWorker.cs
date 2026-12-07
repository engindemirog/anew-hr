using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AnewHr.Infrastructure.Webhooks;

/// <summary>
/// Spec 0024: starts a dispatcher pass every 5 s (on the injected clock) without waiting for slow lanes; on stop the
/// running lanes are cancelled and their leases simply expire. Off when <c>Webhooks:Worker:Enabled</c> is false.
/// </summary>
public sealed partial class WebhookWorker(WebhookDispatcher dispatcher, TimeProvider timeProvider, ILogger<WebhookWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        try
        {
            do
            {
                try
                {
                    await dispatcher.StartPassAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
#pragma warning disable CA1031 // A failed pass (the database away) is retried at the next tick.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    LogPassFailed(logger, exception.GetType().Name);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }

        await dispatcher.DrainAsync();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A webhook delivery pass failed: {ExceptionType}; retried at the next tick.")]
    private static partial void LogPassFailed(ILogger logger, string exceptionType);
}
