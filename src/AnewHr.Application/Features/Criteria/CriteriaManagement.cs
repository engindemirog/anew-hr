using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Positions;
using AnewHr.Application.Features.Positions.Queries.GetPosition;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Criteria;

/// <summary>
/// What every criteria change shares (spec 0009): one transaction that holds the position's row, finds the
/// position as the actor may see it and the criterion on its list, refuses an outdated view, applies the
/// change, appends one record (S6) and saves. It answers the position's details, with the new version.
/// </summary>
public sealed class CriteriaManagement(PositionManagement positions, ICriterionChangeLog changeLog, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    /// <param name="criterionId">The criterion the change is about; none when one is added.</param>
    /// <param name="check">
    /// What else must hold, with the position's row held, before the version is compared (spec 0014: the suggestion an
    /// acceptance is about is still decidable); it refuses by throwing.
    /// </param>
    public Task<PositionDetails> ChangeAsync(
        Guid positionId,
        Guid? criterionId,
        uint version,
        Func<Position, DateTimeOffset, CriterionChange> change,
        CancellationToken cancellationToken,
        Func<Position, CancellationToken, Task>? check = null) =>
        unitOfWork.InTransactionAsync(
            async token =>
            {
                // Lock order: the position row first, then (at save) its criteria and the record (plan 0009, Risks).
                await positions.LockAsync(positionId, token);
                Position position = await positions.FindAsync(positionId, token);

                // A removed criterion, or one of another position, is not found exactly as an unknown id (AC-3, AC-7);
                // it comes before the version, so a dialog on a criterion removed meanwhile says so.
                if (criterionId is { } id && position.FindCriterion(id) is null)
                {
                    throw new NotFoundException();
                }

                if (check is not null)
                {
                    await check(position, token);
                }

                positions.RequireVersion(position, version);
                DateTimeOffset now = timeProvider.GetUtcNow();
                CriterionChange done;
                try
                {
                    done = change(position, now);
                }
                catch (CriteriaChangeRefusedException refused)
                {
                    throw Refusal(refused.Reason);
                }

                changeLog.Append(new CriterionChangeRecord(Guid.CreateVersion7(now), position.TenantId, positions.ActorId, position.Id, done, now));
                await positions.SaveAsync(position, token);
                return await positions.DetailsAsync(position, token);
            },
            cancellationToken);

    private static Exception Refusal(CriteriaRefusal reason) => reason switch
    {
        CriteriaRefusal.NotDraft => new ConflictException(ConflictException.PositionNotDraft),
        CriteriaRefusal.Limit => new ConflictException(ConflictException.CriteriaLimit),
        CriteriaRefusal.Duplicate => new ConflictException(ConflictException.CriterionDuplicate),
        CriteriaRefusal.CannotMove => new ConflictException(ConflictException.CriterionCannotMove),
        _ => new NotFoundException(),
    };
}
