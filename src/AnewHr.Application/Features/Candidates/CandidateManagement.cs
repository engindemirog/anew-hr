using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates.Queries.GetCandidate;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;

namespace AnewHr.Application.Features.Candidates;

/// <summary>
/// What every candidate request shares (spec 0010): the actor and organization from the token, today's UTC
/// date, the candidate inside the organization (any other id is not found, AC-8), its record (S6), and
/// "changed meanwhile" on save.
/// </summary>
public sealed class CandidateManagement(
    ICurrentUser currentUser,
    ICandidateRepository candidates,
    IApplicationRepository applications,
    ICandidateChangeLog changeLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public Guid ActorId => currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    public Guid TenantId => currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    public DateOnly Today => CandidateDates.Today(timeProvider);

    /// <summary>The candidate inside the actor's organization (tenant filter, A7); another organization's is not found exactly as an unknown id.</summary>
    public async Task<Candidate> FindAsync(Guid candidateId, CancellationToken cancellationToken) =>
        await candidates.FindAsync(candidateId, cancellationToken) ?? throw new NotFoundException();

    /// <summary>A change based on an older version is refused before anything changes (Requirement 5).</summary>
    public void RequireVersion(Candidate candidate, uint version)
    {
        if (candidates.VersionOf(candidate) != version)
        {
            throw new ConflictException(ConflictException.CandidateChanged);
        }
    }

    public void Record(Candidate candidate, CandidateChangeKind kind, DateTimeOffset at, ConsentStatus? oldConsentStatus) =>
        changeLog.Append(new CandidateChangeRecord(Guid.CreateVersion7(at), candidate.TenantId, ActorId, candidate.Id, kind, at, oldConsentStatus, candidate.ConsentStatus));

    /// <summary>Saves the change and its record together; a row changed by someone else since it was loaded is "changed meanwhile".</summary>
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == ConflictException.Concurrent)
        {
            throw new ConflictException(ConflictException.CandidateChanged);
        }
    }

    /// <summary>The candidate's record as HR sees it (Requirement 4): contact data, consent, retention and applications; since spec 0022, whether an import created them.</summary>
    public async Task<CandidateDetails> DetailsAsync(Candidate candidate, CancellationToken cancellationToken) =>
        new(
            candidate.Id,
            candidate.BusinessId,
            candidate.FullName,
            candidate.Email,
            candidate.Phone,
            candidate.Source,
            candidate.ConsentStatus,
            candidate.ConsentDate,
            candidate.RetentionEndsOn,
            candidate.RetentionEnded(Today),
            candidate.CreatedAt,
            candidates.VersionOf(candidate),
            await applications.ListForCandidateAsync(candidate.Id, cancellationToken),
            await candidates.CreatedByImportAsync(candidate.Id, cancellationToken));
}
