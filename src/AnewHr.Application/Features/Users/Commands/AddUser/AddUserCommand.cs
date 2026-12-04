using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Setup.Commands.RunSetup;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Users.Commands.AddUser;

/// <summary>An Administrator adds a colleague as Invited and receives their setup link once (spec 0005, Requirement 1).</summary>
public sealed record AddUserCommand(string FullName, string Email, Role Role) : IRequest<IssuedSetupLink>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

/// <summary>Spec 0005, AC-2. Messages are stable codes; the web app translates them (BR-12).</summary>
public sealed class AddUserCommandValidator : AbstractValidator<AddUserCommand>
{
    public AddUserCommandValidator()
    {
        RuleFor(c => c.FullName)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("validation.required")
            .Must(n => n is null || n.Trim().Length <= User.FullNameMaxLength).WithMessage("validation.too-long");
        RuleFor(c => c.Email)
            .Must(e => !string.IsNullOrWhiteSpace(e)).WithMessage("validation.required")
            .Must(RunSetupCommandValidator.BeAnEmailAddress).WithMessage("validation.email");
        RuleFor(c => c.Role).IsInEnum().WithMessage("validation.required");
    }
}

public sealed class AddUserCommandHandler(
    UserAdministration administration,
    IUserRepository users,
    ISignInDirectory directory,
    ISetupLinkRepository setupLinks,
    ISetupLinkTokenFactory tokens,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<AddUserCommand, IssuedSetupLink>
{
    public async Task<IssuedSetupLink> Handle(AddUserCommand request, CancellationToken cancellationToken)
    {
        // One login per e-mail across the installation (spec 0002): looked up across organizations,
        // and the unique index settles a race between two additions.
        if (await directory.FindUserByEmailAsync(User.Normalize(request.Email), cancellationToken) is not null)
        {
            throw new ConflictException(ConflictException.EmailTaken);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Guid tenantId = administration.TenantId;
        User user = User.Invite(Guid.CreateVersion7(now), tenantId, request.FullName, request.Email, request.Role, now);
        SetupLinkToken token = tokens.Create();
        users.Add(user);
        setupLinks.Add(new SetupLink(Guid.CreateVersion7(now), tenantId, user.Id, token.Hash, now));
        administration.Record(user, UserChangeKind.UserAdded, now, newRole: request.Role);
        administration.Record(user, UserChangeKind.SetupLinkIssued, now);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException)
        {
            throw new ConflictException(ConflictException.EmailTaken);
        }

        return new IssuedSetupLink(user.Id, token.Token, now + SetupLink.Lifetime);
    }
}
