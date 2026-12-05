using AnewHr.Application.Features.Positions.Queries.GetPosition;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Criteria.Commands.EditCriterion;

/// <summary>HR changes a criterion's text, type and note on a Draft (spec 0009, Requirement 4, AC-3).</summary>
public sealed record EditCriterionCommand(Guid PositionId, Guid CriterionId, string Text, string Type, string Note, uint Version)
    : IRequest<PositionDetails>, ISecuredRequest, ICriterionContent
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed class EditCriterionCommandValidator : AbstractValidator<EditCriterionCommand>
{
    public EditCriterionCommandValidator() => CriterionContentRules.Apply(this);
}

public sealed class EditCriterionCommandHandler(CriteriaManagement management)
    : IRequestHandler<EditCriterionCommand, PositionDetails>
{
    public Task<PositionDetails> Handle(EditCriterionCommand request, CancellationToken cancellationToken) =>
        management.ChangeAsync(
            request.PositionId,
            request.CriterionId,
            request.Version,
            (position, _) => position.EditCriterion(request.CriterionId, request.Text, CriterionContentRules.ParseType(request.Type), request.Note),
            cancellationToken);
}
