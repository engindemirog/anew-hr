namespace AnewHr.Application.Features.SystemStatus.Queries.GetSystemStatus;

public enum SystemHealth
{
    Healthy,
    Degraded,
}

public enum DatabaseState
{
    Reachable,
    Unreachable,
}

public sealed record GetSystemStatusResponse(SystemHealth Status, string Version, DatabaseState Database);
