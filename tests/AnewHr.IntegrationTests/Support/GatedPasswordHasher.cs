using AnewHr.Application.Common.Security;
using AnewHr.Infrastructure.Security;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// The real password hasher, except that while armed a password check waits at a gate: a test can
/// hold a sign-in between its password check and its session, act meanwhile, then release it
/// (spec 0005, review round 1, H-1).
/// </summary>
public sealed class GatedPasswordHasher : IPasswordHasher
{
    private readonly AspNetPasswordHasher _inner = new();
    private readonly SemaphoreSlim _gate = new(0);
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _armed;

    public void Arm() => _armed = true;

    /// <summary>Completes once a password check is waiting at the gate.</summary>
    public Task Reached => _reached.Task;

    public void Release()
    {
        _armed = false;
        _gate.Release();
    }

    public string Hash(string password) => _inner.Hash(password);

    public bool Verify(string passwordHash, string password)
    {
        bool result = _inner.Verify(passwordHash, password);
        Wait();
        return result;
    }

    public void VerifyAgainstNothing(string password)
    {
        _inner.VerifyAgainstNothing(password);
        Wait();
    }

    private void Wait()
    {
        if (!_armed)
        {
            return;
        }

        _reached.TrySetResult();
        _gate.Wait(TimeSpan.FromSeconds(30));
    }
}
