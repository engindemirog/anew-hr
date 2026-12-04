using AnewHr.Application.Common.Security;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// The real recovery-code factory, except that while armed creating the codes waits at a gate: a test
/// can hold an enrolment confirmation after it switched the second factor on and before it stores the
/// recovery codes, act meanwhile, then release it (spec 0007, review round 1, M-1).
/// </summary>
public sealed class GatedRecoveryCodeFactory : IRecoveryCodeFactory
{
    private readonly SemaphoreSlim _gate = new(0);
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _armed;

    /// <summary>The installation's own factory, set when the container builds this one.</summary>
    public IRecoveryCodeFactory Inner { get; set; } = null!;

    public void Arm() => _armed = true;

    /// <summary>Completes once a creation is waiting at the gate.</summary>
    public Task Reached => _reached.Task;

    public void Release()
    {
        _armed = false;
        _gate.Release();
    }

    public IReadOnlyList<string> Create(int count)
    {
        if (_armed)
        {
            _reached.TrySetResult();
            _gate.Wait(TimeSpan.FromSeconds(30));
        }

        return Inner.Create(count);
    }

    public string HashOf(Guid userId, string code) => Inner.HashOf(userId, code);
}
