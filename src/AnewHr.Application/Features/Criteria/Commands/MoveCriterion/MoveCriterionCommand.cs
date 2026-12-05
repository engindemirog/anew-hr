using AnewHr.Application.Features.Positions.Queries.GetPosition;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Criteria.Commands.MoveCriterion;

/// <summary>HR moves a criterion one place <c>up</c> or <c>down</c> on a Draft (spec 0009, Requirement 4, AC-4).</summary>
public sealed record MoveCriterionCommand(Guid PositionId, Guid CriterionId, string Direction, uint Version)
    : IRequest<PositionDetails>, ISecuredRequest
{
    public const string Up = "up";
    public const string Down = "down";

    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed class MoveCriterionCommandValidator : AbstractValidator<MoveCriterionCommand>
{
    public MoveCriterionCommandValidator() =>
        RuleFor(c => c.Direction)
            .Must(d => d is MoveCriterionCommand.Up or MoveCriterionCommand.Down).WithMessage("criteria.direction-invalid");
}

public sealed class MoveCriterionCommandHandler(CriteriaManagement management)
    : IRequestHandler<MoveCriterionCommand, PositionDetails>
{
    public Task<PositionDetails> Handle(MoveCriterionCommand request, CancellationToken cancellationToken) =>
        management.ChangeAsync(
            request.PositionId,
            request.CriterionId,
            request.Version,
            (position, _) => position.MoveCriterion(request.CriterionId, request.Direction == MoveCriterionCommand.Up ? MoveDirection.Up : MoveDirection.Down),
            cancellationToken);
}
