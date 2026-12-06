using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.InterviewKits.Commands.SuggestQuestions;

/// <summary>
/// HR asks the engine for interview questions for one application's <i>Uncertain</i> criteria (spec 0018, Requirements 1–4).
/// It carries the application's id only: the engine reads the stored assessment's rows, nothing the request could add.
/// Answers the kit card.
/// </summary>
public sealed record SuggestQuestionsCommand(Guid ApplicationId) : IRequest<InterviewKitView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => $"{nameof(SuggestQuestionsCommand)} {{ ApplicationId = {ApplicationId} }}";
}

public sealed class SuggestQuestionsCommandHandler(SuggestQuestionsFlow flow, InterviewKitReading reading) : IRequestHandler<SuggestQuestionsCommand, InterviewKitView>
{
    public async Task<InterviewKitView> Handle(SuggestQuestionsCommand request, CancellationToken cancellationToken)
    {
        await flow.SuggestAsync(request.ApplicationId, cancellationToken);

        // Stored even if the person left meanwhile; the answer is read without their token.
        return await reading.ViewAsync(request.ApplicationId, CancellationToken.None);
    }
}
