using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Criteria.Suggestions.Commands.DismissSuggestion;

/// <summary>
/// HR dismisses a suggestion (spec 0014, Requirement 5): no criterion, no rationale, one decision record. It carries
/// no input beyond ids, so it has no validator; the criteria are not changed, so no version is compared.
/// </summary>
public sealed record DismissSuggestionCommand(Guid PositionId, Guid SuggestionId) : IRequest<CriteriaSuggestionsView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    // Its own text, as every record of the feature (VERIFY round 1, L-1): ids only.
    public override string ToString() => $"{nameof(DismissSuggestionCommand)} {{ PositionId = {PositionId}, SuggestionId = {SuggestionId} }}";
}

public sealed class DismissSuggestionCommandHandler(CriteriaSuggestionManagement management)
    : IRequestHandler<DismissSuggestionCommand, CriteriaSuggestionsView>
{
    public Task<CriteriaSuggestionsView> Handle(DismissSuggestionCommand request, CancellationToken cancellationToken) =>
        management.DismissAsync(request.PositionId, request.SuggestionId, cancellationToken);
}
