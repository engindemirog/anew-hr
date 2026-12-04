using AnewHr.Application.Common.Errors;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Positions.Commands.EditPosition;

/// <summary>
/// HR changes a Draft's fields (spec 0008, Requirement 5, AC-5). <see cref="Version"/> is the version the
/// form was loaded with: a change based on an older one is refused (Requirement 7).
/// </summary>
public sealed record EditPositionCommand(Guid PositionId, string Title, string Unit, Guid? HiringManagerId, string PostingText, uint Version)
    : IRequest<PositionChanged>, ISecuredRequest, IPositionContent
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

/// <summary>The position's version after the change.</summary>
public sealed record PositionChanged(uint Version);

public sealed class EditPositionCommandValidator : AbstractValidator<EditPositionCommand>
{
    public EditPositionCommandValidator() => PositionContentRules.Apply(this);
}

public sealed class EditPositionCommandHandler(PositionManagement management, TimeProvider timeProvider)
    : IRequestHandler<EditPositionCommand, PositionChanged>
{
    public async Task<PositionChanged> Handle(EditPositionCommand request, CancellationToken cancellationToken)
    {
        Position position = await management.FindAsync(request.PositionId, cancellationToken);
        management.RequireVersion(position, request.Version);
        if (!position.CanEdit)
        {
            throw new ConflictException(ConflictException.PositionNotDraft);
        }

        await management.RequireEligibleHiringManagerAsync(request.HiringManagerId, cancellationToken);
        position.Edit(request.Title, request.Unit, request.HiringManagerId, request.PostingText ?? string.Empty);
        management.Record(position, PositionChangeKind.Edited, timeProvider.GetUtcNow(), PositionStatus.Draft);
        return new PositionChanged(await management.SaveAsync(position, cancellationToken));
    }
}
