using AnewHr.Application.Features.Candidates;
using AnewHr.Domain.CandidateEngine;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.InterviewKits.Commands.SubmitScorecard;

/// <summary>One finding of a submitted scorecard: the criterion, the finding's name and the optional note.</summary>
public sealed record ScorecardFindingInput(Guid? CriterionId, string? Finding, string? Note)
{
    /// <summary>The note is user content: never in a log line.</summary>
    public override string ToString() => $"{nameof(ScorecardFindingInput)} {{ CriterionId = {CriterionId}, Finding = {Finding} }}";
}

/// <summary>
/// HR or the position's Hiring Manager submits their own interview scorecard (spec 0018, Requirement 6): the interview date
/// (<c>yyyy-MM-dd</c>, today back to 90 days), the scorecard of theirs it replaces (none for a first), and one finding per
/// criterion of the position in order (a note of 10–1000 characters for <i>Met</i> and <i>Not met</i>; at most 1000
/// otherwise). Answers the kit card.
/// </summary>
public sealed record SubmitScorecardCommand(Guid ApplicationId, string? InterviewDate, Guid? Replaces, IReadOnlyList<ScorecardFindingInput>? Findings)
    : IRequest<InterviewKitView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];

    /// <summary>The notes are user content about a candidate: never in a log line.</summary>
    public override string ToString() => $"{nameof(SubmitScorecardCommand)} {{ ApplicationId = {ApplicationId}, Findings = {Findings?.Count ?? 0} }}";

    /// <summary>A finding's name, exactly one of the four, or none.</summary>
    public static InterviewFinding? FindingOf(string? name) => name switch
    {
        nameof(InterviewFinding.Met) => InterviewFinding.Met,
        nameof(InterviewFinding.NotMet) => InterviewFinding.NotMet,
        nameof(InterviewFinding.StillUnclear) => InterviewFinding.StillUnclear,
        nameof(InterviewFinding.NotCovered) => InterviewFinding.NotCovered,
        _ => null,
    };
}

public sealed class SubmitScorecardCommandValidator : AbstractValidator<SubmitScorecardCommand>
{
    public const string Date = "scorecard.date";
    public const string FindingRequired = "scorecard.finding-required";
    public const string NoteRequired = "scorecard.note-required";
    public const string NoteLength = "scorecard.note-length";
    public const string Criteria = "scorecard.criteria";

    public SubmitScorecardCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(c => c.InterviewDate).Must(d => CandidateDates.TryParse(d, out DateOnly date) && InterviewScorecard.IsInterviewDate(date, CandidateDates.Today(timeProvider)))
            .WithMessage(Date);
        RuleFor(c => c.Findings).Cascade(CascadeMode.Stop)
            .Must(f => f is { Count: > 0 } && f.All(x => x is { CriterionId: { } id } && id != Guid.Empty) && f.Select(x => x.CriterionId).Distinct().Count() == f.Count)
            .WithMessage(Criteria);
        RuleForEach(c => c.Findings).ChildRules(finding =>
        {
            finding.RuleFor(f => f.Finding).Must(n => SubmitScorecardCommand.FindingOf(n) is not null).WithMessage(FindingRequired);
            finding.RuleFor(f => f.Note).Cascade(CascadeMode.Stop)
                .Must((f, n) => SubmitScorecardCommand.FindingOf(f.Finding) is not { } kind || !ScorecardFinding.NeedsNote(kind) || !string.IsNullOrWhiteSpace(n)).WithMessage(NoteRequired)
                .Must((f, n) => string.IsNullOrWhiteSpace(n) || InterviewTexts.LengthOf(n) <= InterviewTexts.NoteMax).WithMessage(NoteLength)
                .Must((f, n) => SubmitScorecardCommand.FindingOf(f.Finding) is not { } kind || !ScorecardFinding.NeedsNote(kind) || InterviewTexts.LengthOf(n!) >= InterviewTexts.NoteMin)
                .WithMessage(NoteLength);
        }).When(c => c.Findings is not null);
    }
}

public sealed class SubmitScorecardCommandHandler(InterviewScorecards scorecards, InterviewKitReading reading) : IRequestHandler<SubmitScorecardCommand, InterviewKitView>
{
    public async Task<InterviewKitView> Handle(SubmitScorecardCommand request, CancellationToken cancellationToken)
    {
        Guid applicationId = await scorecards.SubmitAsync(
            request.ApplicationId,
            CandidateDates.Parse(request.InterviewDate!),
            request.Replaces,
            [.. request.Findings!.Select(f => new SubmittedFinding(f.CriterionId!.Value, SubmitScorecardCommand.FindingOf(f.Finding)!.Value, f.Note))],
            cancellationToken);
        return await reading.ViewAsync(applicationId, cancellationToken);
    }
}
