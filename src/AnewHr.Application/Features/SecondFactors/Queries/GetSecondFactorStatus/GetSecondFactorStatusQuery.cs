using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.SecondFactors.Queries.GetSecondFactorStatus;

/// <summary>My security (spec 0004): whether the second factor is on, whether it may be switched off, and the recovery codes left.</summary>
public sealed record GetSecondFactorStatusQuery : IRequest<GetSecondFactorStatusResponse>, ISecuredRequest
{
    public string[] Roles => Common.Security.Roles.AnySignedIn;
}

public sealed record GetSecondFactorStatusResponse(bool Enabled, bool Mandatory, int RecoveryCodesLeft);

public sealed class GetSecondFactorStatusQueryHandler(ICurrentUser currentUser, IUserRepository users, ISecondFactorRepository secondFactors)
    : IRequestHandler<GetSecondFactorStatusQuery, GetSecondFactorStatusResponse>
{
    public async Task<GetSecondFactorStatusResponse> Handle(GetSecondFactorStatusQuery request, CancellationToken cancellationToken)
    {
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        bool enabled = await secondFactors.FindAsync(user.Id, cancellationToken) is { IsEnabled: true };
        int left = enabled ? await secondFactors.CountUnusedRecoveryCodesAsync(user.Id, cancellationToken) : 0;
        return new GetSecondFactorStatusResponse(enabled, SecondFactorPolicy.IsMandatoryFor(user.Role), left);
    }
}
