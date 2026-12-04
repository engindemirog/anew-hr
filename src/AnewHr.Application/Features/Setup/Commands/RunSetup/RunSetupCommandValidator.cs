using AnewHr.Domain.Identity;
using AnewHr.Domain.Tenancy;
using FluentValidation;

namespace AnewHr.Application.Features.Setup.Commands.RunSetup;

/// <summary>Spec 0002, AC-3. Messages are stable codes; the web app translates them (BR-12).</summary>
public sealed class RunSetupCommandValidator : AbstractValidator<RunSetupCommand>
{
    public const int PasswordMinLength = 12;
    public const int PasswordMaxLength = 128;

    public RunSetupCommandValidator()
    {
        RuleFor(c => c.OrganizationName)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("validation.required")
            .MaximumLength(Tenant.NameMaxLength).WithMessage("validation.too-long");
        RuleFor(c => c.FullName)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("validation.required")
            .MaximumLength(User.FullNameMaxLength).WithMessage("validation.too-long");
        RuleFor(c => c.Email)
            .Must(e => !string.IsNullOrWhiteSpace(e)).WithMessage("validation.required")
            .Must(BeAnEmailAddress).WithMessage("validation.email");
        RuleFor(c => c.Password)
            .Must(p => p is { Length: >= PasswordMinLength and <= PasswordMaxLength }).WithMessage("validation.password-length");
    }

    /// <summary>Also used when an Administrator adds a user (spec 0005, AC-2).</summary>
    internal static bool BeAnEmailAddress(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return true; // reported by the required rule
        }

        string trimmed = email.Trim();
        int at = trimmed.IndexOf('@');
        return trimmed.Length <= User.EmailMaxLength
            && at > 0
            && at == trimmed.LastIndexOf('@')
            && at < trimmed.Length - 1
            && trimmed[(at + 1)..].Contains('.')
            && !trimmed.EndsWith('.')
            && !trimmed.Any(char.IsWhiteSpace);
    }
}
