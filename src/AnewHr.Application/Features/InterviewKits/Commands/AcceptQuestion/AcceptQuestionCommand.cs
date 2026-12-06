using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.InterviewKits.Commands.AcceptQuestion;

/// <summary>
/// HR accepts an engine suggestion into the kit (spec 0018, Requirement 5): as it is (no texts), or edited — the question and
/// the listen-for line as the person wrote them (same lengths; the criterion cannot change). Answers the kit card.
/// </summary>
public sealed record AcceptQuestionCommand(Guid SuggestionId, string? Question, string? ListenFor) : IRequest<InterviewKitView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The texts may quote the CV: never in a log line.</summary>
    public override string ToString() => $"{nameof(AcceptQuestionCommand)} {{ SuggestionId = {SuggestionId}, Edited = {Question is not null || ListenFor is not null} }}";
}

/// <summary>Edited texts follow the kit's rules; an acceptance without them takes the suggestion as it is.</summary>
public sealed class AcceptQuestionCommandValidator : AbstractValidator<AcceptQuestionCommand>
{
    public AcceptQuestionCommandValidator()
    {
        When(c => c.Question is not null || c.ListenFor is not null, () =>
        {
            KitTextRules.Question(RuleFor(c => c.Question));
            KitTextRules.ListenFor(RuleFor(c => c.ListenFor), optional: false);
        });
    }
}

public sealed class AcceptQuestionCommandHandler(InterviewKitEditing editing, InterviewKitReading reading) : IRequestHandler<AcceptQuestionCommand, InterviewKitView>
{
    public async Task<InterviewKitView> Handle(AcceptQuestionCommand request, CancellationToken cancellationToken) =>
        await reading.ViewAsync(await editing.AcceptAsync(request.SuggestionId, request.Question, request.ListenFor, cancellationToken), cancellationToken);
}
