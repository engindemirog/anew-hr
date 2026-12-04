using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.SecondFactors.Commands.StartEnrolment;

/// <summary>
/// Starts (or restarts) enrolment with a new secret, shown once as a typed key and a scannable
/// image (spec 0004, Requirement 3). Reachable while enrolment is due, and from My security.
/// </summary>
public sealed record StartEnrolmentCommand : IRequest<StartEnrolmentResponse>, ISecuredRequest, ISecondFactorStepRequest
{
    public string[] Roles => Common.Security.Roles.AnySignedIn;

    public SessionStage[] PendingStages => [SessionStage.PendingEnrolment];
}

/// <summary>The secret, readable only during enrolment; never printed (AC-8).</summary>
public sealed record StartEnrolmentResponse(string Key, string Link, string QrCodeSvg)
{
    public override string ToString() => nameof(StartEnrolmentResponse);
}

public sealed class StartEnrolmentCommandHandler(
    ICurrentUser currentUser,
    IUserRepository users,
    ISecondFactorRepository secondFactors,
    ITotp totp,
    ISecretProtector secretProtector,
    IQrCodeRenderer qrCodes,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<StartEnrolmentCommand, StartEnrolmentResponse>
{
    public async Task<StartEnrolmentResponse> Handle(StartEnrolmentCommand request, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        SecondFactor? factor = await secondFactors.FindAsync(user.Id, cancellationToken);
        if (factor is { IsEnabled: true })
        {
            // Replacing a switched-on secret without its code would undo the protection.
            throw new ConflictException(ConflictException.SecondFactorAlreadyOn);
        }

        byte[] secret = totp.CreateSecret();
        string protectedSecret = secretProtector.Protect(secret, user.Id);
        if (factor is null)
        {
            secondFactors.Add(new SecondFactor(user.Id, user.TenantId, protectedSecret, now));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else if (!await secondFactors.TryReplacePendingSecretAsync(user.Id, protectedSecret, now, cancellationToken))
        {
            // A parallel confirmation switched it on after the read above: its secret stays (review round 1, L-1).
            throw new ConflictException(ConflictException.SecondFactorAlreadyOn);
        }

        string link = totp.LinkOf(secret, user.Email);
        return new StartEnrolmentResponse(totp.KeyOf(secret), link, qrCodes.Svg(link));
    }
}
