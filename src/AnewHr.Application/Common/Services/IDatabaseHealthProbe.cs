namespace AnewHr.Application.Common.Services;

public interface IDatabaseHealthProbe
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken);
}
