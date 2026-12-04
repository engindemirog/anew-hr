using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Positions.Commands.CreatePosition;

/// <summary>
/// HR writes up a position; it starts as a Draft with its business id at once (spec 0008, Requirement 1,
/// AC-1, AC-2).
/// </summary>
public sealed record CreatePositionCommand(string Title, string Unit, Guid? HiringManagerId, string PostingText)
    : IRequest<CreatedPosition>, ISecuredRequest, IPositionContent
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed record CreatedPosition(Guid Id, string BusinessId);

public sealed class CreatePositionCommandValidator : AbstractValidator<CreatePositionCommand>
{
    public CreatePositionCommandValidator() => PositionContentRules.Apply(this);
}

public sealed class CreatePositionCommandHandler(
    PositionManagement management,
    IPositionRepository positions,
    IPositionNumberAllocator numbers,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<CreatePositionCommand, CreatedPosition>
{
    public Task<CreatedPosition> Handle(CreatePositionCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = management.TenantId;
        Guid actorId = management.ActorId;
        return unitOfWork.InTransactionAsync(async ct =>
        {
            // Refused before a number is taken; a failure after it rolls the number back with the rest (AC-2).
            await management.RequireEligibleHiringManagerAsync(request.HiringManagerId, ct);
            // One instant for the year, the creation time and the record, read before the counter wait, so the
            // year and the creation time always agree (spec 0008, Clarify, Business id; review round 3, Low-1).
            // The list orders by (year, number), not by creation time (VERIFY round 1, L-1).
            DateTimeOffset now = timeProvider.GetUtcNow();
            int year = now.UtcDateTime.Year; // the organization has no time zone yet (spec 0008, Clarify)
            int number = await numbers.NextAsync(tenantId, year, ct);
            var position = Position.Create(
                Guid.CreateVersion7(now), tenantId, year, number, request.Title, request.Unit, request.HiringManagerId, request.PostingText ?? string.Empty, actorId, now);
            positions.Add(position);
            management.Record(position, PositionChangeKind.Created, now, oldStatus: null);
            try
            {
                await unitOfWork.SaveChangesAsync(ct);
            }
            catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
            {
                // Not "changed meanwhile": a new position has no version anyone else changed. A collision here
                // means the counter and the table disagree, a defect answered as a server error (review I-2).
                throw new InvalidOperationException($"Business id {position.BusinessId} is already taken: the position number counter and the positions disagree.", exception);
            }

            return new CreatedPosition(position.Id, position.BusinessId);
        }, cancellationToken);
    }
}
