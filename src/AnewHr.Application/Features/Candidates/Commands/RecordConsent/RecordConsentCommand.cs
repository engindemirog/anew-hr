using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Candidates.Queries.GetCandidate;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Candidates.Commands.RecordConsent;

/// <summary>
/// HR records a consent change as the candidate made it (spec 0010, Requirement 5, AC-5): Not given → Given,
/// Given → Withdrawn, Withdrawn → Given, with its date. <see cref="Version"/> is the candidate's version the
/// record was loaded with; an older one is refused as "changed meanwhile". Answers the record with its new version.
/// </summary>
public sealed record RecordConsentCommand(Guid CandidateId, string Status, string? Date, uint Version) : IRequest<CandidateDetails>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>The consent date is a date the candidate gave: it never reaches a log line (AC-9).</summary>
    public override string ToString() => $"{nameof(RecordConsentCommand)} {{ CandidateId = {CandidateId}, Status = {Status}, Version = {Version} }}";
}

public sealed class RecordConsentCommandValidator : AbstractValidator<RecordConsentCommand>
{
    public RecordConsentCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(c => c.Status).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage("validation.required")
            .Must(s => CandidateContentRules.TryParse<ConsentStatus>(s, out _)).WithMessage("candidates.consent-invalid");
        CandidateContentRules.ConsentDate(RuleFor(c => c.Date), timeProvider);
    }
}

public sealed class RecordConsentCommandHandler(CandidateManagement management, TimeProvider timeProvider)
    : IRequestHandler<RecordConsentCommand, CandidateDetails>
{
    public async Task<CandidateDetails> Handle(RecordConsentCommand request, CancellationToken cancellationToken)
    {
        Candidate candidate = await management.FindAsync(request.CandidateId, cancellationToken);
        management.RequireVersion(candidate, request.Version);
        DateTimeOffset now = timeProvider.GetUtcNow();
        ConsentStatus before;
        try
        {
            before = candidate.RecordConsent(CandidateContentRules.Parse<ConsentStatus>(request.Status), CandidateDates.Parse(request.Date!));
        }
        catch (ConsentChangeRefusedException refused)
        {
            throw new ConflictException(refused.Reason == ConsentRefusal.DateBeforeCurrent ? ConflictException.ConsentDateOrder : ConflictException.ConsentTransition);
        }

        // The change and its record in one save: one transaction, the candidate's version checked (S6, Requirement 5).
        management.Record(candidate, CandidateChangeKind.ConsentRecorded, now, before);
        await management.SaveAsync(cancellationToken);
        return await management.DetailsAsync(candidate, cancellationToken);
    }
}
