using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Criteria.Suggestions.Queries.GetCriteriaSuggestions;

/// <summary>
/// The newest answer of a position's suggestions (spec 0014, Requirement 3). HR only: a Hiring Manager and an
/// Administrator never see suggestions, only the criteria accepted from them.
/// </summary>
public sealed record GetCriteriaSuggestionsQuery(Guid PositionId) : IRequest<CriteriaSuggestionsView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    // Its own text, as every record of the feature (VERIFY round 1, L-1): ids only.
    public override string ToString() => $"{nameof(GetCriteriaSuggestionsQuery)} {{ PositionId = {PositionId} }}";
}

public sealed class GetCriteriaSuggestionsQueryHandler(CriteriaSuggestionManagement management)
    : IRequestHandler<GetCriteriaSuggestionsQuery, CriteriaSuggestionsView>
{
    public Task<CriteriaSuggestionsView> Handle(GetCriteriaSuggestionsQuery request, CancellationToken cancellationToken) =>
        management.ViewAsync(request.PositionId, cancellationToken);
}
