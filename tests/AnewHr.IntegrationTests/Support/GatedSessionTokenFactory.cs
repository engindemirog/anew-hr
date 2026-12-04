using AnewHr.Application.Common.Security;
using AnewHr.Infrastructure.Security;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// The real session token factory, except that while armed creating a token waits at a gate: a test
/// can hold a sign-in after it read the user under its shared lock and before it stores the session,
/// act meanwhile, then release it (spec 0005, review round 2, L-1).
/// </summary>
public sealed class GatedSessionTokenFactory : ISessionTokenFactory
{
    private readonly SessionTokenFactory _inner = new();
    private readonly SemaphoreSlim _gate = new(0);
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _armed;

    public void Arm() => _armed = true;

    /// <summary>Completes once a token creation is waiting at the gate.</summary>
    public Task Reached => _reached.Task;

    public void Release()
    {
        _armed = false;
        _gate.Release();
    }

    public SessionToken Create()
    {
        if (_armed)
        {
            _reached.TrySetResult();
            _gate.Wait(TimeSpan.FromSeconds(30));
        }

        return _inner.Create();
    }

    public string HashOf(string token) => _inner.HashOf(token);
}
