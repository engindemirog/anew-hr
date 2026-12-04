using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Auth.Commands.VerifySecondFactor;

/// <summary>
/// The code step after the password (spec 0004, Requirement 1): a current one-time code or one
/// unused recovery code completes the pending session. Exactly one of the two is given.
/// </summary>
public sealed record VerifySecondFactorCommand(string? Code, string? RecoveryCode)
    : IRequest<SessionStartedResponse>, ISecuredRequest, ISecondFactorStepRequest
{
    public const int MaxLength = 32;

    public string[] Roles => Common.Security.Roles.AnySignedIn;

    public SessionStage[] PendingStages => [SessionStage.PendingSecondFactor];

    /// <summary>Never prints a code, should the request ever be logged (AC-8).</summary>
    public override string ToString() => nameof(VerifySecondFactorCommand);
}

public sealed class VerifySecondFactorCommandValidator : AbstractValidator<VerifySecondFactorCommand>
{
    public VerifySecondFactorCommandValidator()
    {
        RuleFor(c => c.Code)
            .Must((command, code) => string.IsNullOrWhiteSpace(code) != string.IsNullOrWhiteSpace(command.RecoveryCode))
            .WithMessage("validation.required")
            .Must(code => code is null || code.Length <= VerifySecondFactorCommand.MaxLength).WithMessage("validation.code");
        RuleFor(c => c.RecoveryCode)
            .Must(code => code is null || code.Length <= VerifySecondFactorCommand.MaxLength).WithMessage("validation.code");
    }
}
