using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.InterviewKits.Commands.DismissQuestion;

/// <summary>HR dismisses an engine suggestion (spec 0018, Requirement 5): one append-only decision. Answers the kit card.</summary>
public sealed record DismissQuestionCommand(Guid SuggestionId) : IRequest<InterviewKitView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(DismissQuestionCommand)} {{ SuggestionId = {SuggestionId} }}";
}

public sealed class DismissQuestionCommandHandler(InterviewKitEditing editing, InterviewKitReading reading) : IRequestHandler<DismissQuestionCommand, InterviewKitView>
{
    public async Task<InterviewKitView> Handle(DismissQuestionCommand request, CancellationToken cancellationToken) =>
        await reading.ViewAsync(await editing.DismissAsync(request.SuggestionId, cancellationToken), cancellationToken);
}
