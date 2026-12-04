using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Queries.ListUsers;

/// <summary>The Administrator's list of their own organization's users (spec 0002, Requirement 5).</summary>
public sealed record ListUsersQuery : IRequest<ListUsersResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record ListUsersResponse(IReadOnlyList<UserListItem> Users);

public sealed record UserListItem(Guid Id, string FullName, string Email, Role Role, UserStatus Status);

public sealed class ListUsersQueryHandler(IUserRepository users) : IRequestHandler<ListUsersQuery, ListUsersResponse>
{
    public async Task<ListUsersResponse> Handle(ListUsersQuery request, CancellationToken cancellationToken)
    {
        // The tenant filter (A7) limits the list to the signed-in person's tenant (BR-09).
        IReadOnlyList<User> all = await users.ListAsync(cancellationToken);
        return new ListUsersResponse(all.Select(u => new UserListItem(u.Id, u.FullName, u.Email, u.Role, u.Status)).ToList());
    }
}
