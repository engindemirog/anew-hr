using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Commands.ResetSecondFactor;

/// <summary>
/// Resets another user's second factor (spec 0007): the authenticator and every recovery code stop
/// working and every session of theirs ends. An Administrator or HR Manager enrols again at the next
/// sign-in; anyone else signs in with the password alone. Never the Administrator's own (AC-4).
/// </summary>
public sealed record ResetSecondFactorCommand(Guid UserId) : IRequest<ResetSecondFactorResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record ResetSecondFactorResponse;

public sealed class ResetSecondFactorCommandHandler(
    UserAdministration administration,
    IAdministratorGuard guard,
    ISecondFactorRepository secondFactors,
    ISessionRepository sessions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ResetSecondFactorCommand, ResetSecondFactorResponse>
{
    public Task<ResetSecondFactorResponse> Handle(ResetSecondFactorCommand request, CancellationToken cancellationToken)
    {
        administration.RefuseSelf(request.UserId);
        return unitOfWork.InTransactionAsync(async ct =>
        {
            // Held until commit: a reset waits for a parallel reset, role change or deactivation, so an
            // Administrator demoted a moment ago is refused, and two resets of one user reset once (AC-4).
            await guard.LockOrganizationAsync(administration.TenantId, ct);
            User user = await administration.FindAsync(request.UserId, ct);
            await administration.RequireActorStillAdministratorAsync(ct);
            DateTimeOffset now = timeProvider.GetUtcNow();

            // One lock order on every path: organization, then the dependent rows (second factor, recovery
            // codes), then the user row, then the sessions (docs/conventions.md, Known traps).
            if (!await secondFactors.TryResetAsync(user.Id, ct))
            {
                throw new ConflictException(ConflictException.SecondFactorOff);
            }

            // Before the sessions end: a sign-in that already read the user under its shared lock stores its
            // session first and is ended here; a later one waits and finds no second factor (spec 0005, H-1).
            await guard.LockUserAsync(user.Id, ct);
            await sessions.EndAllForUserAsync(user.Id, now, ct);
            administration.Record(user, UserChangeKind.SecondFactorReset, now);
            await unitOfWork.SaveChangesAsync(ct);
            return new ResetSecondFactorResponse();
        }, cancellationToken);
    }
}
