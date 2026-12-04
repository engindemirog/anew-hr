using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using AnewHr.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.Persistence.Repositories;

/// <summary>
/// The rules of <see cref="SignInThrottle"/>, each as one atomic SQL statement: an EF
/// read-modify-write would lose updates under parallel sign-ins (review round 1, H-1).
/// </summary>
internal sealed class SignInThrottleRepository(AnewHrDbContext context) : ISignInThrottleRepository
{
    public async Task<int> ReserveAttemptAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        DateTimeOffset lockUntil = now + SignInThrottle.LockDuration;
        int limit = SignInThrottle.FailureLimit;

        // ToListAsync without further operators: EF runs the statement as written, uncomposed.
        List<int> attempt = await context.Database.SqlQuery<int>($"""
            INSERT INTO sign_in_throttles (normalized_email, consecutive_failures, locked_until)
            VALUES ({normalizedEmail}, 1, NULL)
            ON CONFLICT (normalized_email) DO UPDATE SET
              consecutive_failures = CASE
                WHEN sign_in_throttles.locked_until IS NOT NULL AND sign_in_throttles.locked_until <= {now} THEN 1
                ELSE sign_in_throttles.consecutive_failures + 1 END,
              locked_until = CASE
                WHEN sign_in_throttles.locked_until IS NOT NULL AND sign_in_throttles.locked_until <= {now} THEN NULL
                WHEN sign_in_throttles.locked_until IS NULL AND sign_in_throttles.consecutive_failures + 1 > {limit} THEN {lockUntil}
                ELSE sign_in_throttles.locked_until END
            RETURNING consecutive_failures AS "Value"
            """).ToListAsync(cancellationToken);
        return attempt.Single();
    }

    public async Task LockAsync(string normalizedEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        DateTimeOffset lockUntil = now + SignInThrottle.LockDuration;
        await context.Database.ExecuteSqlAsync($"""
            UPDATE sign_in_throttles SET locked_until = {lockUntil}
            WHERE normalized_email = {normalizedEmail} AND (locked_until IS NULL OR locked_until <= {now})
            """, cancellationToken);
    }

    public async Task ForgiveAttemptAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlAsync($"""
            UPDATE sign_in_throttles SET consecutive_failures = GREATEST(consecutive_failures - 1, 0)
            WHERE normalized_email = {normalizedEmail} AND locked_until IS NULL
            """, cancellationToken);

    public async Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlAsync($"""
            UPDATE sign_in_throttles SET consecutive_failures = 0, locked_until = NULL
            WHERE normalized_email = {normalizedEmail}
            """, cancellationToken);
}
