using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Commands.ReactivateUser;

/// <summary>Active again with the existing password, or Invited when none was set (spec 0005, Requirement 6, AC-7).</summary>
public sealed record ReactivateUserCommand(Guid UserId) : IRequest<ReactivateUserResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record ReactivateUserResponse(UserStatus Status);

public sealed class ReactivateUserCommandHandler(UserAdministration administration, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : IRequestHandler<ReactivateUserCommand, ReactivateUserResponse>
{
    public async Task<ReactivateUserResponse> Handle(ReactivateUserCommand request, CancellationToken cancellationToken)
    {
        User user = await administration.FindAsync(request.UserId, cancellationToken);
        if (user.Status != UserStatus.Deactivated)
        {
            throw new ConflictException(ConflictException.NotDeactivated);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        user.Reactivate();
        administration.Record(user, UserChangeKind.Reactivated, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new ReactivateUserResponse(user.Status);
    }
}
