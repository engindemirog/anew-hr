using AnewHr.Application.Features.Candidates;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Pipeline.Commands.MoveApplications;

/// <summary>
/// HR moves 1 to 50 applications of one position's stage one step forward at once, with one reason and an optional
/// note (spec 0020, Requirement 4, AC-4): all or none. Each item carries the version the board showed. Answers how
/// many moved and to which stage.
/// </summary>
public sealed record MoveApplicationsCommand(Guid PositionId, string FromStage, IReadOnlyList<BulkMoveItem>? Items, string Reason, string? Note) : IRequest<BulkMoveView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The note is user content: the text form gives ids, the count and the reason only.</summary>
    public override string ToString() => $"{nameof(MoveApplicationsCommand)} {{ PositionId = {PositionId}, FromStage = {FromStage}, Items = {Items?.Count}, Reason = {Reason} }}";
}

/// <summary>
/// Everything a bulk move can be refused for without reading an application (spec 0020, AC-5): the stage (one that
/// has a next stage), 1 to 50 items, no id twice, a reason of the next stage's list, <i>Other</i> with a note, and a
/// note within its bounds when written.
/// </summary>
public sealed class MoveApplicationsCommandValidator : AbstractValidator<MoveApplicationsCommand>
{
    public MoveApplicationsCommandValidator()
    {
        RuleFor(c => c.FromStage).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage("validation.required")
            .Must(s => CandidateContentRules.TryParse(s, out ApplicationStage stage) && stage != ApplicationStage.Outcome).WithMessage(MoveApplication.MoveApplicationCommandValidator.StageInvalid);
        RuleFor(c => c.Items).Cascade(CascadeMode.Stop)
            .Must(i => i is { Count: >= 1 and <= DecisionRules.BulkMax }).WithMessage(DecisionRules.BulkSize)
            .Must(i => i!.Select(x => x.ApplicationId).Distinct().Count() == i!.Count).WithMessage(DecisionRules.BulkDuplicate);
        RuleFor(c => c.Reason).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage(DecisionRules.ReasonRequired)
            .Must(s => CandidateContentRules.TryParse<MoveReason>(s, out _)).WithMessage(DecisionRules.ReasonInvalid)
            .Must((c, s) => !CandidateContentRules.TryParse(c.FromStage, out ApplicationStage from) || from == ApplicationStage.Outcome
                || MoveReasons.Allows(from + 1, CandidateContentRules.Parse<MoveReason>(s))).WithMessage(DecisionRules.ReasonNotAllowed);
        RuleFor(c => c.Note).Cascade(CascadeMode.Stop)
            .Must((c, n) => !(c.Reason == nameof(MoveReason.Other) && CandidateContentRules.IsBlank(n))).WithMessage(DecisionRules.NoteRequired);
        DecisionRules.Note(RuleFor(c => c.Note));
    }
}

public sealed class MoveApplicationsCommandHandler(PipelineDecisions decisions) : IRequestHandler<MoveApplicationsCommand, BulkMoveView>
{
    public Task<BulkMoveView> Handle(MoveApplicationsCommand request, CancellationToken cancellationToken)
    {
        ApplicationStage from = CandidateContentRules.Parse<ApplicationStage>(request.FromStage);
        MoveReason reason = CandidateContentRules.Parse<MoveReason>(request.Reason);
        return decisions.DecideManyAsync(request.PositionId, from, request.Items!, request.Note, (application, now) => application.Move(from + 1, reason, now), cancellationToken);
    }
}
