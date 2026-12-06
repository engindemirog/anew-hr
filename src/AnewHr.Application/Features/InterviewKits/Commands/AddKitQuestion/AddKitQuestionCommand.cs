using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.InterviewKits.Commands.AddKitQuestion;

/// <summary>
/// HR adds their own question to any criterion of the position (spec 0018, Requirement 5): question 10–500, listen-for
/// optional (10–300 when given). Not word-checked — the person is responsible. Answers the kit card.
/// </summary>
public sealed record AddKitQuestionCommand(Guid ApplicationId, Guid? CriterionId, string? Question, string? ListenFor) : IRequest<InterviewKitView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The texts are user content about a candidate: never in a log line.</summary>
    public override string ToString() => $"{nameof(AddKitQuestionCommand)} {{ ApplicationId = {ApplicationId}, CriterionId = {CriterionId} }}";
}

public sealed class AddKitQuestionCommandValidator : AbstractValidator<AddKitQuestionCommand>
{
    public AddKitQuestionCommandValidator()
    {
        RuleFor(c => c.CriterionId).Must(id => id is { } value && value != Guid.Empty).WithMessage(KitTextRules.CriterionRequired);
        KitTextRules.Question(RuleFor(c => c.Question));
        KitTextRules.ListenFor(RuleFor(c => c.ListenFor), optional: true);
    }
}

public sealed class AddKitQuestionCommandHandler(InterviewKitEditing editing, InterviewKitReading reading) : IRequestHandler<AddKitQuestionCommand, InterviewKitView>
{
    public async Task<InterviewKitView> Handle(AddKitQuestionCommand request, CancellationToken cancellationToken) =>
        await reading.ViewAsync(await editing.AddAsync(request.ApplicationId, request.CriterionId!.Value, request.Question!, request.ListenFor, cancellationToken), cancellationToken);
}
