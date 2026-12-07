using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace AnewHr.Infrastructure.Webhooks;

/// <summary>
/// Spec 0024 settings. <c>Webhooks:Worker:Enabled</c> (default true) runs the delivery worker in this process (tests turn
/// it off and drive it pass by pass). <c>Webhooks:Development:LoopbackReceiverPort</c> admits <c>https://localhost:{port}</c>
/// as a destination, for a receiver on the developer's machine — only in Development: the host refuses to start with it
/// anywhere else (plan 0024, step 6).
/// </summary>
public sealed record WebhookSettings(bool WorkerEnabled, int? LoopbackReceiverPort)
{
    public const string WorkerEnabledKey = "Webhooks:Worker:Enabled";
    public const string LoopbackReceiverPortKey = "Webhooks:Development:LoopbackReceiverPort";

    public static WebhookSettings From(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        bool enabled = !bool.TryParse(configuration[WorkerEnabledKey], out bool parsed) || parsed;
        string? port = configuration[LoopbackReceiverPortKey];
        int? loopback = string.IsNullOrWhiteSpace(port)
            ? null
            : int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value is > 0 and <= 65535
                ? value
                : throw new InvalidOperationException($"{LoopbackReceiverPortKey} must be a port number.");
        return new WebhookSettings(enabled, loopback);
    }
}
