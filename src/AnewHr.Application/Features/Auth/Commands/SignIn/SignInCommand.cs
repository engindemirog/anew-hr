using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Auth.Commands.SignIn;

/// <summary>Spec 0002, Requirements 2–3.</summary>
public sealed record SignInCommand(string Email, string Password) : IRequest<SessionStartedResponse>, IAnonymousRequest
{
    public override string ToString() => nameof(SignInCommand);
}

public sealed class SignInCommandValidator : AbstractValidator<SignInCommand>
{
    public SignInCommandValidator()
    {
        RuleFor(c => c.Email)
            .Must(e => !string.IsNullOrWhiteSpace(e)).WithMessage("validation.required")
            // Longer than any stored address: refused here instead of failing in the database (review round 1, L-2).
            .Must(e => e is null || User.Normalize(e).Length <= User.EmailMaxLength).WithMessage("validation.email"); // as setup does (review round 2, Low)
        RuleFor(c => c.Password).Must(p => !string.IsNullOrEmpty(p)).WithMessage("validation.required");
    }
}
