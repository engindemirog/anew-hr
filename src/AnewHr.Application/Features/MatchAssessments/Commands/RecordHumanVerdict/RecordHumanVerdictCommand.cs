using AnewHr.Domain.CandidateEngine;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.MatchAssessments.Commands.RecordHumanVerdict;

/// <summary>
/// HR records their own verdict on one row of the shown assessment, with a note (spec 0016, Requirement 7). Hiring
/// Managers do not record verdicts in this slice (B-103). Answers the card.
/// </summary>
public sealed record RecordHumanVerdictCommand(Guid AssessmentId, Guid CriterionId, MatchVerdict? Verdict, string? Note) : IRequest<MatchAssessmentView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The note is user content: never in a log line (Known traps: MVC logs arguments at Trace).</summary>
    public override string ToString() => $"{nameof(RecordHumanVerdictCommand)} {{ AssessmentId = {AssessmentId}, CriterionId = {CriterionId}, Verdict = {Verdict} }}";
}

/// <summary>A verdict of the three, and a note of 10 to 1000 characters after trimming (code points).</summary>
public sealed class RecordHumanVerdictCommandValidator : AbstractValidator<RecordHumanVerdictCommand>
{
    public const string VerdictRequired = "match.verdict-required";
    public const string NoteLength = "match.note-length";

    public RecordHumanVerdictCommandValidator()
    {
        RuleFor(c => c.Verdict).Must(v => v is { } verdict && Enum.IsDefined(verdict)).WithMessage(VerdictRequired);
        RuleFor(c => c.Note).Cascade(CascadeMode.Stop)
            .Must(n => n is not null).WithMessage(NoteLength)
            .Must(n => HumanVerdictNote.LengthOf(n!) is >= HumanVerdictNote.MinLength and <= HumanVerdictNote.MaxLength).WithMessage(NoteLength);
    }
}

public sealed class RecordHumanVerdictCommandHandler(MatchHumanVerdicts verdicts, MatchAssessmentReading reading)
    : IRequestHandler<RecordHumanVerdictCommand, MatchAssessmentView>
{
    public async Task<MatchAssessmentView> Handle(RecordHumanVerdictCommand request, CancellationToken cancellationToken)
    {
        Guid applicationId = await verdicts.RecordAsync(request.AssessmentId, request.CriterionId, request.Verdict!.Value, request.Note!, cancellationToken);
        return await reading.ViewAsync(applicationId, cancellationToken);
    }
}
