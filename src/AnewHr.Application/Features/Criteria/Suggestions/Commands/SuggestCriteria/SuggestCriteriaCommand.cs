using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Criteria.Suggestions.Commands.SuggestCriteria;

/// <summary>
/// HR asks the engine to suggest criteria from a draft's posting text (spec 0014, Requirements 1, 2 and 4). It carries
/// only the position's id: the engine reads the stored posting text, nothing the request could add.
/// </summary>
public sealed record SuggestCriteriaCommand(Guid PositionId) : IRequest<CriteriaSuggestionsView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    // Its own text, as every record of the feature (VERIFY round 1, L-1): ids only.
    public override string ToString() => $"{nameof(SuggestCriteriaCommand)} {{ PositionId = {PositionId} }}";
}

public sealed class SuggestCriteriaCommandHandler(CriteriaSuggestionManagement management)
    : IRequestHandler<SuggestCriteriaCommand, CriteriaSuggestionsView>
{
    public Task<CriteriaSuggestionsView> Handle(SuggestCriteriaCommand request, CancellationToken cancellationToken) =>
        management.SuggestAsync(request.PositionId, cancellationToken);
}
