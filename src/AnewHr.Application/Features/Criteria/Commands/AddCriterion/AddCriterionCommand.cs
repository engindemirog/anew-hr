using AnewHr.Application.Features.Positions.Queries.GetPosition;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Criteria.Commands.AddCriterion;

/// <summary>
/// HR adds a criterion to a Draft; it goes last (spec 0009, Requirement 1, AC-1). <see cref="Version"/> is
/// the position's version the screen was loaded with (Requirement 6).
/// </summary>
public sealed record AddCriterionCommand(Guid PositionId, string Text, string Type, string Note, uint Version)
    : IRequest<PositionDetails>, ISecuredRequest, ICriterionContent
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed class AddCriterionCommandValidator : AbstractValidator<AddCriterionCommand>
{
    public AddCriterionCommandValidator() => CriterionContentRules.Apply(this);
}

public sealed class AddCriterionCommandHandler(CriteriaManagement management)
    : IRequestHandler<AddCriterionCommand, PositionDetails>
{
    public Task<PositionDetails> Handle(AddCriterionCommand request, CancellationToken cancellationToken) =>
        management.ChangeAsync(
            request.PositionId,
            criterionId: null,
            request.Version,
            (position, now) => position.AddCriterion(Guid.CreateVersion7(now), request.Text, CriterionContentRules.ParseType(request.Type), request.Note, now),
            cancellationToken);
}
