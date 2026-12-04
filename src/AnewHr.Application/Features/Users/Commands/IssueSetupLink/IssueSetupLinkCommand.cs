using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Commands.IssueSetupLink;

/// <summary>A new setup link for an invited user; the previous one stops working (spec 0005, Requirement 3).</summary>
public sealed record IssueSetupLinkCommand(Guid UserId) : IRequest<IssuedSetupLink>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed class IssueSetupLinkCommandHandler(
    UserAdministration administration,
    IAdministratorGuard guard,
    ISetupLinkRepository setupLinks,
    ISetupLinkTokenFactory tokens,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<IssueSetupLinkCommand, IssuedSetupLink>
{
    public Task<IssuedSetupLink> Handle(IssueSetupLinkCommand request, CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(async ct =>
        {
            // Held until commit: a parallel issue or deactivation of the same user waits here and then reads
            // the user afresh, so at most one link stays usable (review round 1, L-1).
            await guard.LockOrganizationAsync(administration.TenantId, ct);
            User user = await administration.FindAsync(request.UserId, ct);
            if (user.Status != UserStatus.Invited)
            {
                throw new ConflictException(ConflictException.NotInvited);
            }

            DateTimeOffset now = timeProvider.GetUtcNow();
            SetupLinkToken token = tokens.Create();
            await setupLinks.ReplaceUnusedAsync(user.Id, now, ct);
            setupLinks.Add(new SetupLink(Guid.CreateVersion7(now), user.TenantId, user.Id, token.Hash, now));
            administration.Record(user, UserChangeKind.SetupLinkIssued, now);
            await unitOfWork.SaveChangesAsync(ct);
            return new IssuedSetupLink(user.Id, token.Token, now + SetupLink.Lifetime);
        }, cancellationToken);
}
