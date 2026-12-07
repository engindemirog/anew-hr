using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using FluentValidation;
using Microsoft.Extensions.Logging;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Candidates.Commands.RecordCandidate;

/// <summary>
/// HR records a candidate by hand (spec 0010, Requirement 1, AC-1): full name, e-mail and/or phone, source,
/// consent (<c>Given</c> with its date, or <c>NotGiven</c>) and retention end. Dates are <c>yyyy-MM-dd</c>.
/// The candidate gets their business id at once.
/// </summary>
public sealed record RecordCandidateCommand(string FullName, string? Email, string? Phone, string Source, string ConsentStatus, string? ConsentDate, string RetentionEndsOn)
    : IRequest<RecordedCandidate>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    /// <summary>Personal data: the text form names no value, so no log line can hold one (AC-9).</summary>
    public override string ToString() => nameof(RecordCandidateCommand);
}

public sealed record RecordedCandidate(Guid Id, string BusinessId);

/// <summary>Spec 0010, Requirement 2 (AC-3): every refusal names its field and a code, never the value.</summary>
public sealed class RecordCandidateCommandValidator : AbstractValidator<RecordCandidateCommand>
{
    public RecordCandidateCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(c => c.FullName).Cascade(CascadeMode.Stop)
            .Must(n => !CandidateContentRules.IsBlank(n)).WithMessage("validation.required")
            .Must(n => n.Trim().Length <= Candidate.FullNameMaxLength).WithMessage("validation.too-long");
        RuleFor(c => c.Email).Cascade(CascadeMode.Stop)
            .Must((c, e) => !CandidateContentRules.IsBlank(e) || !CandidateContentRules.IsBlank(c.Phone)).WithMessage("candidates.contact-required")
            .Must(e => CandidateContentRules.IsBlank(e) || e!.Trim().Length <= Candidate.EmailMaxLength).WithMessage("validation.too-long")
            .Must(e => CandidateContentRules.IsBlank(e) || CandidateContentRules.IsEmail(e!)).WithMessage("validation.email");
        RuleFor(c => c.Phone).Cascade(CascadeMode.Stop)
            .Must((c, p) => !CandidateContentRules.IsBlank(p) || !CandidateContentRules.IsBlank(c.Email)).WithMessage("candidates.contact-required")
            .Must(p => CandidateContentRules.IsBlank(p) || CandidateContentRules.IsPhone(p!)).WithMessage("candidates.phone-invalid");
        RuleFor(c => c.Source).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage("validation.required")
            .Must(s => CandidateContentRules.TryParse<CandidateSource>(s, out _)).WithMessage("candidates.source-invalid");

        // Intake records Given or Not given; Withdrawn exists only after a Given (Clarify, Consent).
        RuleFor(c => c.ConsentStatus).Cascade(CascadeMode.Stop)
            .Must(s => !CandidateContentRules.IsBlank(s)).WithMessage("validation.required")
            .Must(s => s is nameof(Domain.Recruiting.ConsentStatus.Given) or nameof(Domain.Recruiting.ConsentStatus.NotGiven)).WithMessage("candidates.consent-invalid");
        When(c => c.ConsentStatus == nameof(Domain.Recruiting.ConsentStatus.Given), () => CandidateContentRules.ConsentDate(RuleFor(c => c.ConsentDate), timeProvider));
        When(c => c.ConsentStatus == nameof(Domain.Recruiting.ConsentStatus.NotGiven), () =>
            RuleFor(c => c.ConsentDate).Must(CandidateContentRules.IsBlank).WithMessage("candidates.date-not-allowed"));

        // From tomorrow up to exactly two years from today (Clarify, Retention end).
        RuleFor(c => c.RetentionEndsOn).Cascade(CascadeMode.Stop)
            .Must(d => !CandidateContentRules.IsBlank(d)).WithMessage("validation.required")
            .Must(d => CandidateDates.TryParse(d, out _)).WithMessage("validation.date")
            .Must(d => CandidateDates.Parse(d) > CandidateDates.Today(timeProvider)).WithMessage("candidates.retention-too-soon")
            .Must(d => CandidateDates.Parse(d) <= CandidateDates.LatestRetentionEnd(CandidateDates.Today(timeProvider))).WithMessage("candidates.retention-too-late");
    }
}

public sealed partial class RecordCandidateCommandHandler(
    CandidateManagement management,
    ICandidateRepository candidates,
    ICandidateNumberAllocator numbers,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<RecordCandidateCommandHandler> logger)
    : IRequestHandler<RecordCandidateCommand, RecordedCandidate>
{
    public async Task<RecordedCandidate> Handle(RecordCandidateCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = management.TenantId;
        Guid actorId = management.ActorId;
        RecordedCandidate recorded = await unitOfWork.InTransactionAsync(async ct =>
        {
            DateTimeOffset now = timeProvider.GetUtcNow();
            ConsentStatus consent = CandidateContentRules.Parse<ConsentStatus>(request.ConsentStatus);

            // The number is taken last before saving; any failure after it rolls the number back with the rest (AC-2).
            int number = await numbers.NextAsync(tenantId, ct);
            var candidate = Candidate.Create(
                Guid.CreateVersion7(now),
                tenantId,
                number,
                request.FullName,
                request.Email,
                request.Phone,
                CandidateContentRules.Parse<CandidateSource>(request.Source),
                consent,
                consent == ConsentStatus.Given ? CandidateDates.Parse(request.ConsentDate!) : null,
                CandidateDates.Parse(request.RetentionEndsOn),
                actorId,
                now);
            candidates.Add(candidate);
            management.Record(candidate, CandidateChangeKind.Created, now, oldConsentStatus: null);
            try
            {
                await unitOfWork.SaveChangesAsync(ct);
            }
            catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
            {
                // A new candidate has no version anyone else changed: a collision means the counter and the table disagree.
                throw new InvalidOperationException($"Business id {candidate.BusinessId} is already taken: the candidate number counter and the candidates disagree.", exception);
            }

            return new RecordedCandidate(candidate.Id, candidate.BusinessId);
        }, cancellationToken);

        // Logs name a candidate by internal id only, never by business id, name or contact data (AC-9; spec 0024, F-7).
        LogRecorded(logger, recorded.Id);
        return recorded;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Candidate {CandidateId} recorded")]
    private static partial void LogRecorded(ILogger logger, Guid candidateId);
}
