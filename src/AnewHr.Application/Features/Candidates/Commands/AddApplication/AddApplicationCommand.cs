using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Candidates.Queries.GetCandidate;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Candidates.Commands.AddApplication;

/// <summary>
/// HR adds a candidate to an Open position (spec 0010, Requirement 6, AC-6): the application starts in
/// Screening, masked. Refused when the position is not Open, the candidate already applied to it, or their
/// retention end has passed. Consent is not needed (Clarify, What consent gates). Answers the candidate's record.
/// </summary>
public sealed record AddApplicationCommand(Guid CandidateId, Guid PositionId) : IRequest<CandidateDetails>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed class AddApplicationCommandHandler(
    CandidateManagement management,
    IApplicationRepository applications,
    IApplicationChangeLog changeLog,
    IUnitOfWork unitOfWork,
    IWebhookOutbox webhooks,
    TimeProvider timeProvider)
    : IRequestHandler<AddApplicationCommand, CandidateDetails>
{
    public Task<CandidateDetails> Handle(AddApplicationCommand request, CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(
            async ct =>
            {
                // A plain read: no candidate lock is taken, so no path locks a candidate and then a position (plan 0010, Risks).
                Candidate candidate = await management.FindAsync(request.CandidateId, ct);

                // Lock order: the position row (share), then the new application row, then the record. A close of the
                // position waits for this share lock, or this one waits for the close and then reads Closed (AC-6).
                PositionStatus status = await applications.ShareLockPositionAsync(request.PositionId, ct) ?? throw new NotFoundException();
                if (status != PositionStatus.Open)
                {
                    throw new ConflictException(ConflictException.PositionNotOpen);
                }

                if (candidate.RetentionEnded(management.Today))
                {
                    throw new ConflictException(ConflictException.RetentionEnded);
                }

                DateTimeOffset now = timeProvider.GetUtcNow();
                var application = JobApplication.Create(Guid.CreateVersion7(now), management.TenantId, candidate.Id, request.PositionId, management.ActorId, now);

                // The unique index decides between two identical adds: the second finds the first and is refused (AC-6).
                if (!await applications.AddIfAbsentAsync(application, ct))
                {
                    throw new ConflictException(ConflictException.AlreadyApplied);
                }

                changeLog.Append(new ApplicationChangeRecord(
                    Guid.CreateVersion7(now), application.TenantId, application.CreatedByUserId, application.Id, candidate.Id, application.PositionId, ApplicationChangeKind.Created, now, application.Stage));

                // Spec 0024 (AC-3): the event is queued in this transaction, saved with the application or not at all.
                await webhooks.QueueAsync(WebhookEventDraft.Created(now, application.PositionId, candidate.BusinessId, application.Stage), ct);
                await unitOfWork.SaveChangesAsync(ct);
                return await management.DetailsAsync(candidate, ct);
            },
            cancellationToken);
}
