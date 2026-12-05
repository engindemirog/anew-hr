using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Positions.Queries.GetPosition;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Positions;

/// <summary>
/// What every position change shares (spec 0008): the position as the actor may see it, the version it
/// was loaded with, an eligible hiring manager, the record (S6), and "changed meanwhile" on save.
/// </summary>
public sealed class PositionManagement(
    ICurrentUser currentUser,
    PositionVisibility visibility,
    IPositionRepository positions,
    IPositionChangeLog changeLog,
    IStaffDirectory staff,
    IUnitOfWork unitOfWork)
{
    public Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    public Guid TenantId => currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    /// <summary>
    /// The position inside the actor's organization (tenant filter, A7) and row rule; any other id is not
    /// found exactly as an unknown one (AC-7, AC-8).
    /// </summary>
    public async Task<Position> FindAsync(Guid positionId, CancellationToken cancellationToken) =>
        await positions.FindAsync(positionId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();

    /// <summary>Holds the position's row for the rest of the transaction (spec 0009): criteria changes queue on it.</summary>
    public Task LockAsync(Guid positionId, CancellationToken cancellationToken) => positions.LockAsync(positionId, cancellationToken);

    public uint VersionOf(Position position) => positions.VersionOf(position);

    /// <summary>The position as its details screen shows it, criteria in their order (spec 0008, Requirement 4; spec 0009, Requirement 7).</summary>
    public async Task<PositionDetails> DetailsAsync(Position position, CancellationToken cancellationToken) =>
        new(
            position.Id,
            position.BusinessId,
            position.Title,
            position.Unit,
            await HiringManagerOfAsync(position, cancellationToken),
            position.PostingText,
            position.Status,
            position.CreatedAt,
            position.OpenedAt,
            position.ClosedAt,
            VersionOf(position),
            [.. position.Criteria.Select(c => new CriterionDetails(c.Id, c.Text, c.Type, c.VerifiabilityNote, c.FromSuggestion))]);

    /// <summary>A change based on an older version is refused before anything changes (Requirement 7).</summary>
    public void RequireVersion(Position position, uint version)
    {
        if (positions.VersionOf(position) != version)
        {
            throw new ConflictException(ConflictException.PositionChanged);
        }
    }

    /// <summary>None, or an active Hiring Manager of the organization (Requirement 2, AC-3).</summary>
    public async Task RequireEligibleHiringManagerAsync(Guid? hiringManagerUserId, CancellationToken cancellationToken)
    {
        if (hiringManagerUserId is { } userId && !await staff.IsActiveHiringManagerAsync(userId, cancellationToken))
        {
            throw new ConflictException(ConflictException.HiringManagerInvalid);
        }
    }

    public async Task<StaffMember?> HiringManagerOfAsync(Position position, CancellationToken cancellationToken)
    {
        if (position.HiringManagerUserId is not { } userId)
        {
            return null;
        }

        IReadOnlyDictionary<Guid, string> names = await staff.FullNamesAsync([userId], cancellationToken);
        return names.TryGetValue(userId, out string? name) ? new StaffMember(userId, name) : null;
    }

    public void Record(Position position, PositionChangeKind kind, DateTimeOffset at, PositionStatus? oldStatus) =>
        changeLog.Append(new PositionChangeRecord(Guid.CreateVersion7(at), position.TenantId, ActorId, position.Id, kind, at, oldStatus, position.Status));

    /// <summary>
    /// Saves the change and its record together. A row changed by someone else since it was loaded fails
    /// the version check at save: "changed meanwhile", nothing overwritten (Requirement 7).
    /// </summary>
    public async Task<uint> SaveAsync(Position position, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
        {
            throw new ConflictException(ConflictException.PositionChanged);
        }

        return positions.VersionOf(position);
    }

    /// <summary>
    /// A status change (Requirement 6): found, not outdated, allowed from its status, then saved with its
    /// record. <paramref name="refusal"/> names why a change the status does not allow is refused.
    /// The position's row is held first and the time read only then: a change that waited for an add's share
    /// lock (spec 0010) is never stamped earlier than the application it let land (plan 0010, A-8).
    /// </summary>
    public Task<uint> ChangeStatusAsync(
        Guid positionId,
        uint version,
        PositionChangeKind kind,
        Func<Position, string?> refusal,
        Action<Position, DateTimeOffset> apply,
        TimeProvider clock,
        CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(
            async token =>
            {
                await LockAsync(positionId, token);
                Position position = await FindAsync(positionId, token);
                RequireVersion(position, version);
                if (refusal(position) is { } code)
                {
                    throw new ConflictException(code);
                }

                DateTimeOffset now = clock.GetUtcNow();
                PositionStatus before = position.Status;
                apply(position, now);
                Record(position, kind, now, before);
                return await SaveAsync(position, token);
            },
            cancellationToken);
}
