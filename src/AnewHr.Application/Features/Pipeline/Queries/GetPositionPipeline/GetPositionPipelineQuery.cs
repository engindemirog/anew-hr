using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Pipeline.Queries.GetPositionPipeline;

/// <summary>
/// A position's pipeline, masked (spec 0011, Requirement 6, AC-6): HR, and the Hiring Manager the position names.
/// The position is read through the row rule of spec 0008, so a position not naming a Hiring Manager is not found
/// exactly as an unknown one (AC-7). Administrators and Employees are refused.
/// </summary>
public sealed record GetPositionPipelineQuery(Guid PositionId) : IRequest<PositionPipelineView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];
}

public sealed class GetPositionPipelineQueryHandler(PositionVisibility visibility, IPositionRepository positions, IPipelineRepository pipeline, TimeProvider timeProvider)
    : IRequestHandler<GetPositionPipelineQuery, PositionPipelineView>
{
    public async Task<PositionPipelineView> Handle(GetPositionPipelineQuery request, CancellationToken cancellationToken)
    {
        Position position = await positions.FindAsync(request.PositionId, visibility.Scope, cancellationToken) ?? throw new NotFoundException();
        return new PositionPipelineView(position.Id, position.BusinessId, position.Title, position.Status, await pipeline.ListForPositionAsync(position.Id, Candidates.CandidateDates.Today(timeProvider), cancellationToken));
    }
}
