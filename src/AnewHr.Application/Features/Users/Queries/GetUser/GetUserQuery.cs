using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Queries.GetUser;

/// <summary>One user of the Administrator's own organization; another organization's id is not found (spec 0005, AC-9).</summary>
public sealed record GetUserQuery(Guid UserId) : IRequest<UserDetails>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

/// <summary>
/// <see cref="IsSelf"/> lets the screen leave out the changes an Administrator cannot make to themselves.
/// <see cref="SecondFactorOn"/> is true once enrolment completed; <see cref="SecondFactorRequired"/> tells the
/// screen whether a reset sends the person to enrolment at their next sign-in (spec 0007, AC-7).
/// </summary>
public sealed record UserDetails(Guid Id, string FullName, string Email, Role Role, UserStatus Status, bool IsSelf, bool SecondFactorOn, bool SecondFactorRequired);

public sealed class GetUserQueryHandler(UserAdministration administration, ISecondFactorRepository secondFactors) : IRequestHandler<GetUserQuery, UserDetails>
{
    public async Task<UserDetails> Handle(GetUserQuery request, CancellationToken cancellationToken)
    {
        User user = await administration.FindAsync(request.UserId, cancellationToken);
        bool secondFactorOn = await secondFactors.FindAsync(user.Id, cancellationToken) is { IsEnabled: true };
        return new UserDetails(
            user.Id, user.FullName, user.Email, user.Role, user.Status, user.Id == administration.ActorId,
            secondFactorOn, SecondFactorPolicy.IsMandatoryFor(user.Role));
    }
}
