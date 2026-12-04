using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Auth;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.SecondFactors.Commands.ConfirmEnrolment;

/// <summary>
/// Completes enrolment with a current code from the app (spec 0004, Requirement 3): switches the
/// second factor on and returns the 10 recovery codes, once. A sign-in waiting for this enrolment
/// is completed as well.
/// </summary>
public sealed record ConfirmEnrolmentCommand(string Code) : IRequest<ConfirmEnrolmentResponse>, ISecuredRequest, ISecondFactorStepRequest
{
    public string[] Roles => Common.Security.Roles.AnySignedIn;

    public SessionStage[] PendingStages => [SessionStage.PendingEnrolment];

    public override string ToString() => nameof(ConfirmEnrolmentCommand);
}

/// <summary>The recovery codes, readable this once only; <see cref="Started"/> when a pending sign-in was completed.</summary>
public sealed record ConfirmEnrolmentResponse(IReadOnlyList<string> RecoveryCodes, SessionStartedResponse? Started)
{
    public override string ToString() => nameof(ConfirmEnrolmentResponse);
}

public sealed class ConfirmEnrolmentCommandValidator : AbstractValidator<ConfirmEnrolmentCommand>
{
    public ConfirmEnrolmentCommandValidator() =>
        RuleFor(c => c.Code)
            .Must(code => !string.IsNullOrWhiteSpace(code)).WithMessage("validation.required")
            .Must(code => code is null || code.Length <= 32).WithMessage("validation.code");
}

public sealed class ConfirmEnrolmentCommandHandler(
    ICurrentUser currentUser,
    IUserRepository users,
    ISessionRepository sessions,
    ISecondFactorRepository secondFactors,
    ISignInThrottleRepository throttles,
    ITotp totp,
    ISecretProtector secretProtector,
    IRecoveryCodeFactory recoveryCodeFactory,
    ISessionTokenFactory sessionTokens,
    IAccessTokenIssuer accessTokens,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ConfirmEnrolmentCommand, ConfirmEnrolmentResponse>
{
    public async Task<ConfirmEnrolmentResponse> Handle(ConfirmEnrolmentCommand request, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        if (!user.CanSignIn)
        {
            // Deactivated while this sign-in was enrolling (spec 0005, review round 1, H-1).
            await sessions.EndAllForUserAsync(user.Id, now, cancellationToken);
            throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        }
        SecondFactor factor = await secondFactors.FindAsync(user.Id, cancellationToken) switch
        {
            null => throw new ConflictException(ConflictException.SecondFactorOff),
            { IsEnabled: true } => throw new ConflictException(ConflictException.SecondFactorAlreadyOn),
            { } pending => pending,
        };

        byte[] secret = secretProtector.Unprotect(factor.ProtectedSecret, user.Id);
        if (totp.MatchStep(secret, request.Code, now) is not { } step)
        {
            throw new AuthenticationFailedException(AuthenticationFailedException.InvalidCode);
        }

        // Switching on and storing the codes are one transaction (spec 0007, review round 1, M-1): an
        // Administrator's reset between two autocommit writes would delete the factor and then miss the
        // codes stored after it, leaving them valid for the next enrolment. Lock order: second factor,
        // then recovery codes, then (their foreign key) a key-share lock on the user, the order of the reset.
        IReadOnlyList<string> codes = await unitOfWork.InTransactionAsync(async ct =>
        {
            if (!await secondFactors.TryEnableAsync(user.Id, factor.ProtectedSecret, step, now, ct))
            {
                // A parallel confirmation switched it on first (its recovery codes count), or a restart
                // replaced the secret this code was checked against: never switch on an unscanned secret (L-1).
                throw new ConflictException(ConflictException.SecondFactorAlreadyOn);
            }

            IReadOnlyList<string> created = recoveryCodeFactory.Create(SecondFactorPolicy.RecoveryCodeCount);
            secondFactors.AddRecoveryCodes(created.Select(code =>
                new RecoveryCode(Guid.CreateVersion7(now), user.TenantId, user.Id, recoveryCodeFactory.HashOf(user.Id, code))));
            await unitOfWork.SaveChangesAsync(ct);
            return created;
        }, cancellationToken);

        SessionStartedResponse? started = null;
        if (await sessions.FindAsync(currentUser.SessionId!.Value, cancellationToken) is { Stage: SessionStage.PendingEnrolment } session)
        {
            SessionToken sessionToken = sessionTokens.Create();
            if (!await secondFactors.TryCompleteSessionAsync(session.Id, sessionToken.Hash, now, cancellationToken))
            {
                throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
            }

            // The sign-in is complete only now: its failure series ends here (Amendment A-4).
            await throttles.ResetAsync(user.NormalizedEmail, cancellationToken);
            started = new SessionStartedResponse(accessTokens.Issue(user, session.Id), sessionToken.Token);
        }

        return new ConfirmEnrolmentResponse(codes, started);
    }
}
