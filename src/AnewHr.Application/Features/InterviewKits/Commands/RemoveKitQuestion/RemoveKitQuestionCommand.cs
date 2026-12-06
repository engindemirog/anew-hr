using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.InterviewKits.Commands.RemoveKitQuestion;

/// <summary>HR removes a question from the kit (spec 0018, Requirement 5): kept on record, no longer shown. Answers the kit card.</summary>
public sealed record RemoveKitQuestionCommand(Guid QuestionId) : IRequest<InterviewKitView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(RemoveKitQuestionCommand)} {{ QuestionId = {QuestionId} }}";
}

public sealed class RemoveKitQuestionCommandHandler(InterviewKitEditing editing, InterviewKitReading reading) : IRequestHandler<RemoveKitQuestionCommand, InterviewKitView>
{
    public async Task<InterviewKitView> Handle(RemoveKitQuestionCommand request, CancellationToken cancellationToken) =>
        await reading.ViewAsync(await editing.RemoveAsync(request.QuestionId, cancellationToken), cancellationToken);
}
