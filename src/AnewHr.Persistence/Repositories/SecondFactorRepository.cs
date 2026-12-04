using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// The conditional updates run through LINQ <c>ExecuteUpdate</c>/<c>ExecuteDelete</c>: one statement
/// each, and the named tenant filter still applies (A7), unlike raw SQL.
/// </summary>
internal sealed class SecondFactorRepository(AnewHrDbContext context) : ISecondFactorRepository
{
    public Task<SecondFactor?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        context.SecondFactors.SingleOrDefaultAsync(f => f.UserId == userId, cancellationToken);

    public void Add(SecondFactor secondFactor) => context.SecondFactors.Add(secondFactor);

    public async Task<bool> TryReplacePendingSecretAsync(Guid userId, string protectedSecret, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.SecondFactors
            .Where(f => f.UserId == userId && f.EnabledAt == null)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(f => f.ProtectedSecret, protectedSecret)
                    .SetProperty(f => f.CreatedAt, now)
                    .SetProperty(f => f.LastAcceptedStep, (long?)null),
                cancellationToken) == 1;

    public void AddRecoveryCodes(IEnumerable<RecoveryCode> recoveryCodes) => context.RecoveryCodes.AddRange(recoveryCodes);

    public Task<int> CountUnusedRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken) =>
        context.RecoveryCodes.CountAsync(c => c.UserId == userId && c.UsedAt == null, cancellationToken);

    public async Task<bool> TryAcceptStepAsync(Guid userId, long step, CancellationToken cancellationToken) =>
        await context.SecondFactors
            .Where(f => f.UserId == userId && f.EnabledAt != null && (f.LastAcceptedStep == null || f.LastAcceptedStep < step))
            .ExecuteUpdateAsync(set => set.SetProperty(f => f.LastAcceptedStep, step), cancellationToken) == 1;

    public async Task<bool> TryEnableAsync(Guid userId, string verifiedProtectedSecret, long step, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.SecondFactors
            .Where(f => f.UserId == userId && f.EnabledAt == null && f.ProtectedSecret == verifiedProtectedSecret)
            .ExecuteUpdateAsync(
                set => set.SetProperty(f => f.EnabledAt, now).SetProperty(f => f.LastAcceptedStep, step),
                cancellationToken) == 1;

    public async Task<bool> TryUseRecoveryCodeAsync(Guid userId, string hash, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.RecoveryCodes
            .Where(c => c.UserId == userId && c.Hash == hash && c.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.UsedAt, now), cancellationToken) == 1;

    public async Task<bool> TryResetAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await context.SecondFactors.Where(f => f.UserId == userId && f.EnabledAt != null).ExecuteDeleteAsync(cancellationToken) != 1)
        {
            return false;
        }

        await context.RecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        return true;
    }

    public async Task RemoveAsync(Guid userId, CancellationToken cancellationToken)
    {
        await context.RecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await context.SecondFactors.Where(f => f.UserId == userId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<bool> TryCompleteSessionAsync(Guid sessionId, string tokenHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.Sessions
            .Where(s => s.Id == sessionId && s.Stage != SessionStage.Complete && s.EndedAt == null && s.PendingUntil > now)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(s => s.Stage, SessionStage.Complete)
                    .SetProperty(s => s.PendingUntil, (DateTimeOffset?)null)
                    .SetProperty(s => s.CurrentTokenHash, tokenHash)
                    .SetProperty(s => s.PreviousTokenHash, (string?)null)
                    .SetProperty(s => s.LastUsedAt, now),
                cancellationToken) == 1;
}
