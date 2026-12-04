using AnewHr.Domain.Identity;

namespace AnewHr.Application.Common.Persistence;

/// <summary>
/// Second factors and recovery codes of the current tenant (tenant filter, A7). Every "accept once"
/// rule is one atomic conditional update whose affected-row count decides, so parallel requests
/// cannot use a code twice (docs/conventions.md, Known traps; spec 0004, AC-4, AC-5).
/// </summary>
public interface ISecondFactorRepository
{
    Task<SecondFactor?> FindAsync(Guid userId, CancellationToken cancellationToken);

    void Add(SecondFactor secondFactor);

    void AddRecoveryCodes(IEnumerable<RecoveryCode> recoveryCodes);

    Task<int> CountUnusedRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="step"/> as accepted if it is newer than the last accepted one; false if it is not.</summary>
    Task<bool> TryAcceptStepAsync(Guid userId, long step, CancellationToken cancellationToken);

    /// <summary>Switches a pending enrolment on with its first accepted step; false if it is already on or gone.</summary>
    Task<bool> TryEnableAsync(Guid userId, long step, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Marks the unused recovery code with this hash as used; false if there is none.</summary>
    Task<bool> TryUseRecoveryCodeAsync(Guid userId, string hash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Deletes the second factor and every recovery code of the user.</summary>
    Task RemoveAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Completes a pending session with the token that is handed out; false if it is not pending any more.</summary>
    Task<bool> TryCompleteSessionAsync(Guid sessionId, string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);
}
