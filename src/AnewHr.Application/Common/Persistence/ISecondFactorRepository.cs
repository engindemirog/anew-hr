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

    /// <summary>
    /// Gives a pending enrolment a new secret only while it is still pending (`enabled_at IS NULL`);
    /// false if it was switched on meanwhile, so a restart never overwrites an enabled secret (review round 1, L-1).
    /// </summary>
    Task<bool> TryReplacePendingSecretAsync(Guid userId, string protectedSecret, DateTimeOffset now, CancellationToken cancellationToken);

    void AddRecoveryCodes(IEnumerable<RecoveryCode> recoveryCodes);

    Task<int> CountUnusedRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="step"/> as accepted if it is newer than the last accepted one; false if it is not.</summary>
    Task<bool> TryAcceptStepAsync(Guid userId, long step, CancellationToken cancellationToken);

    /// <summary>
    /// Switches a pending enrolment on with its first accepted step, only if it still holds the secret
    /// the code was checked against; false if it is already on, gone, or was restarted with a new
    /// secret meanwhile (review round 1, L-1).
    /// </summary>
    Task<bool> TryEnableAsync(Guid userId, string verifiedProtectedSecret, long step, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Marks the unused recovery code with this hash as used; false if there is none.</summary>
    Task<bool> TryUseRecoveryCodeAsync(Guid userId, string hash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// An Administrator's reset (spec 0007): deletes the user's second factor only while it is on
    /// (`enabled_at IS NOT NULL`), then every recovery code of theirs. False, with nothing deleted, when
    /// it is off or pending, or a parallel reset took it first (AC-4). Second factor before recovery
    /// codes: the lock order of every path that writes both (plan 0007, Risks). The row is locked first in
    /// any state, so a reset waits for an enrolment confirmation in flight (review round 1, M-1).
    /// </summary>
    Task<bool> TryResetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Deletes the second factor and every recovery code of the user.</summary>
    Task RemoveAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Completes a pending session with the token that is handed out; false if it is not pending any more.</summary>
    Task<bool> TryCompleteSessionAsync(Guid sessionId, string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);
}
