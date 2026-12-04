using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Setup.Commands.RunSetup;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.SetupLinks.Commands.SetPassword;

/// <summary>
/// The invited person sets their password through their setup link, without being signed in
/// (spec 0005, Requirement 3, AC-3, AC-4). The link is used at most once.
/// </summary>
public sealed record SetPasswordCommand(string Token, string Password, string RepeatPassword) : IRequest<SetPasswordResponse>, IAnonymousRequest
{
    // Neither the link nor the password appears in logs or exception text (AC-11).
    public override string ToString() => nameof(SetPasswordCommand);
}

public sealed record SetPasswordResponse;

public sealed class SetPasswordCommandValidator : AbstractValidator<SetPasswordCommand>
{
    public SetPasswordCommandValidator()
    {
        RuleFor(c => c.Token).Must(t => !string.IsNullOrWhiteSpace(t) && t.Length <= 128).WithMessage("setup-link.invalid");
        RuleFor(c => c.Password)
            .Must(p => p is { Length: >= RunSetupCommandValidator.PasswordMinLength and <= RunSetupCommandValidator.PasswordMaxLength })
            .WithMessage("validation.password-length");
        RuleFor(c => c.RepeatPassword)
            .Must((c, repeat) => string.Equals(c.Password, repeat, StringComparison.Ordinal)).WithMessage("validation.passwords-differ");
    }
}

public sealed class SetPasswordCommandHandler(
    ISetupLinkDirectory directory,
    ISetupLinkTokenFactory tokens,
    IPasswordHasher passwordHasher,
    IUserChangeLog changeLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<SetPasswordCommand, SetPasswordResponse>
{
    public Task<SetPasswordResponse> Handle(SetPasswordCommand request, CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(async ct =>
        {
            DateTimeOffset now = timeProvider.GetUtcNow();
            SetupLink link = await directory.TryUseAsync(tokens.HashOf(request.Token), now, ct)
                ?? throw new ConflictException(ConflictException.SetupLinkInvalid);
            if (await directory.FindUserAsync(link.UserId, ct) is not { Status: UserStatus.Invited } user)
            {
                throw new ConflictException(ConflictException.SetupLinkInvalid); // rolls the link's use back
            }

            user.SetPassword(passwordHasher.Hash(request.Password));
            changeLog.Append(new UserChangeRecord(Guid.CreateVersion7(now), user.TenantId, user.Id, user.Id, UserChangeKind.PasswordSet, now));
            await unitOfWork.SaveChangesAsync(ct);
            return new SetPasswordResponse();
        }, cancellationToken);
}
