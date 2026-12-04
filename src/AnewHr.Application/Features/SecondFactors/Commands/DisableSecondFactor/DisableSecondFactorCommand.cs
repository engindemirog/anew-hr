using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.SecondFactors.Commands.DisableSecondFactor;

/// <summary>
/// Switches the second factor off with a current code (spec 0004, Requirement 4) and deletes the
/// recovery codes. Refused for Administrators and HR Managers. Wrong codes count toward the lock.
/// </summary>
public sealed record DisableSecondFactorCommand(string Code) : IRequest<DisableSecondFactorResponse>, ISecuredRequest
{
    public string[] Roles => Common.Security.Roles.AnySignedIn;

    public override string ToString() => nameof(DisableSecondFactorCommand);
}

public sealed record DisableSecondFactorResponse;

public sealed class DisableSecondFactorCommandValidator : AbstractValidator<DisableSecondFactorCommand>
{
    public DisableSecondFactorCommandValidator() =>
        RuleFor(c => c.Code)
            .Must(code => !string.IsNullOrWhiteSpace(code)).WithMessage("validation.required")
            .Must(code => code is null || code.Length <= 32).WithMessage("validation.code");
}

public sealed class DisableSecondFactorCommandHandler(
    ICurrentUser currentUser,
    IUserRepository users,
    ISecondFactorRepository secondFactors,
    ISignInThrottleRepository throttles,
    ITotp totp,
    ISecretProtector secretProtector,
    TimeProvider timeProvider)
    : IRequestHandler<DisableSecondFactorCommand, DisableSecondFactorResponse>
{
    public async Task<DisableSecondFactorResponse> Handle(DisableSecondFactorCommand request, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        if (SecondFactorPolicy.IsMandatoryFor(user.Role))
        {
            throw new ConflictException(ConflictException.SecondFactorMandatory);
        }

        SecondFactor factor = await secondFactors.FindAsync(user.Id, cancellationToken) is { IsEnabled: true } enabled
            ? enabled
            : throw new ConflictException(ConflictException.SecondFactorOff);

        int attempt = await throttles.ReserveAttemptAsync(user.NormalizedEmail, now, cancellationToken);
        if (attempt > SignInThrottle.FailureLimit)
        {
            throw new AuthenticationFailedException(AuthenticationFailedException.Locked);
        }

        byte[] secret = secretProtector.Unprotect(factor.ProtectedSecret, user.Id);
        if (totp.MatchStep(secret, request.Code, now) is not { } step
            || !await secondFactors.TryAcceptStepAsync(user.Id, step, cancellationToken))
        {
            if (attempt >= SignInThrottle.FailureLimit)
            {
                await throttles.LockAsync(user.NormalizedEmail, now, cancellationToken);
            }

            throw new AuthenticationFailedException(AuthenticationFailedException.InvalidCode);
        }

        await throttles.ResetAsync(user.NormalizedEmail, cancellationToken);
        await secondFactors.RemoveAsync(user.Id, cancellationToken);
        return new DisableSecondFactorResponse();
    }
}
