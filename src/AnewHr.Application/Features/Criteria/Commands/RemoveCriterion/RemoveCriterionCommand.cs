using AnewHr.Application.Features.Positions.Queries.GetPosition;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Criteria.Commands.RemoveCriterion;

/// <summary>
/// HR removes a criterion from a Draft (spec 0009, Requirement 4, AC-3): it leaves the list and is kept as
/// removed; the rest close the gap. It carries no input beyond ids and the version, so it has no validator.
/// </summary>
public sealed record RemoveCriterionCommand(Guid PositionId, Guid CriterionId, uint Version)
    : IRequest<PositionDetails>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed class RemoveCriterionCommandHandler(CriteriaManagement management)
    : IRequestHandler<RemoveCriterionCommand, PositionDetails>
{
    public Task<PositionDetails> Handle(RemoveCriterionCommand request, CancellationToken cancellationToken) =>
        management.ChangeAsync(request.PositionId, request.CriterionId, request.Version, (position, now) => position.RemoveCriterion(request.CriterionId, now), cancellationToken);
}
