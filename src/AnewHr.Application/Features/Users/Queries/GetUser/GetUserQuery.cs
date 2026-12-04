using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Queries.GetUser;

/// <summary>One user of the Administrator's own organization; another organization's id is not found (spec 0005, AC-9).</summary>
public sealed record GetUserQuery(Guid UserId) : IRequest<UserDetails>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

/// <summary><see cref="IsSelf"/> lets the screen leave out the changes an Administrator cannot make to themselves.</summary>
public sealed record UserDetails(Guid Id, string FullName, string Email, Role Role, UserStatus Status, bool IsSelf);

public sealed class GetUserQueryHandler(UserAdministration administration) : IRequestHandler<GetUserQuery, UserDetails>
{
    public async Task<UserDetails> Handle(GetUserQuery request, CancellationToken cancellationToken)
    {
        User user = await administration.FindAsync(request.UserId, cancellationToken);
        return new UserDetails(user.Id, user.FullName, user.Email, user.Role, user.Status, user.Id == administration.ActorId);
    }
}
