using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.SecondFactors;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.IntegrationKeys.Commands.CreateIntegrationKey;

/// <summary>
/// An Administrator creates an integration key (spec 0023, Requirement 1, AC-1): a name, one or both permissions, an
/// expiry from the list, and a current authenticator code. The answer holds the key text, once. Administrators only.
/// </summary>
public sealed record CreateIntegrationKeyCommand(string Name, IReadOnlyList<string> Permissions, int ExpiresInDays, string Code)
    : IRequest<CreatedIntegrationKey>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];

    /// <summary>The code is a credential: never printed (MVC logs arguments at Trace; Known traps, spec 0010).</summary>
    public override string ToString() => $"{nameof(CreateIntegrationKeyCommand)} {{ ExpiresInDays = {ExpiresInDays} }}";
}

/// <summary>The new key's id and its text — the only answer that ever holds it (AC-1). No text form prints the key.</summary>
public sealed record CreatedIntegrationKey(Guid Id, string Key)
{
    public override string ToString() => $"{nameof(CreatedIntegrationKey)} {{ Id = {Id} }}";
}

public sealed class CreateIntegrationKeyCommandValidator : AbstractValidator<CreateIntegrationKeyCommand>
{
    public CreateIntegrationKeyCommandValidator()
    {
        RuleFor(c => c.Name).Cascade(CascadeMode.Stop)
            .Must(n => IntegrationKeyRules.NameOf(n).Length > 0).WithMessage("validation.required")
            .Must(IntegrationKeyRules.NameFits).WithMessage("validation.too-long")
            .Must(IntegrationKeyRules.NameIsOneLine).WithMessage(IntegrationKeyRules.NameLineBreak);
        RuleFor(c => c.Permissions).Cascade(CascadeMode.Stop)
            .Must(p => p is { Count: > 0 }).WithMessage(IntegrationKeyRules.PermissionRequired)
            .Must(p => p.All(v => IntegrationKeyRules.TryParsePermission(v, out _)) && p.Distinct(StringComparer.Ordinal).Count() == p.Count)
            .WithMessage(IntegrationKeyRules.PermissionUnknown);
        RuleFor(c => c.ExpiresInDays).Must(IntegrationKeyExpiry.IsAllowed).WithMessage(IntegrationKeyRules.ExpiryUnknown);
        RuleFor(c => c.Code).Cascade(CascadeMode.Stop)
            .Must(code => !string.IsNullOrWhiteSpace(code)).WithMessage("validation.required")
            .Must(code => code.Length <= 32).WithMessage("validation.code");
    }
}

/// <summary>
/// In order (plan 0023, step 3): the cap and the name are checked first, so a refusal there costs no code; then the
/// fresh code (<see cref="FreshCodeCheck"/>: counted on the sign-in lock, accepted once); then, in one transaction under
/// the organization's row lock (as the last-Administrator rule), the cap and the name again, the key with its hash, and
/// its change record. Two parallel creates of a 10th and 11th key queue on the lock: one is refused.
/// </summary>
public sealed class CreateIntegrationKeyCommandHandler(
    ICurrentUser currentUser,
    IUserRepository users,
    ISecondFactorRepository secondFactors,
    ISignInThrottleRepository throttles,
    ITotp totp,
    ISecretProtector secretProtector,
    IIntegrationKeyHasher hasher,
    IIntegrationKeyRepository keys,
    IIntegrationKeyChangeLog changeLog,
    IAdministratorGuard guard,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<CreateIntegrationKeyCommand, CreatedIntegrationKey>
{
    public async Task<CreatedIntegrationKey> Handle(CreateIntegrationKeyCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        DateTimeOffset now = timeProvider.GetUtcNow();
        string name = IntegrationKeyRules.NameOf(request.Name);
        HashSet<IntegrationPermission> permissions = [.. request.Permissions.Select(p => IntegrationKeyRules.TryParsePermission(p, out IntegrationPermission parsed) ? parsed : throw new ArgumentException("Unknown permission.", nameof(request)))];
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);

        await RefuseUnavailableAsync(name, now, cancellationToken);
        await new FreshCodeCheck(throttles, secondFactors, totp, secretProtector)
            .RequireAsync(user, await secondFactors.FindAsync(user.Id, cancellationToken), request.Code, now, cancellationToken);

        IntegrationKeyText text = IntegrationKeyText.Generate();
        Guid id = await unitOfWork.InTransactionAsync(
            async ct =>
            {
                await guard.LockOrganizationAsync(tenantId, ct);
                await RefuseUnavailableAsync(name, now, ct);
                var key = new IntegrationKey(
                    Guid.CreateVersion7(now),
                    tenantId,
                    text.PublicId,
                    hasher.Hash(text.Secret),
                    name,
                    permissions.Contains(IntegrationPermission.ReadPositions),
                    permissions.Contains(IntegrationPermission.ReadApplications),
                    user.Id,
                    now,
                    now.AddDays(request.ExpiresInDays));
                keys.Add(key);
                changeLog.Append(new IntegrationKeyChangeRecord(Guid.CreateVersion7(now), tenantId, user.Id, key.Id, IntegrationKeyChangeKind.Created, now));
                await unitOfWork.SaveChangesAsync(ct);
                return key.Id;
            },
            cancellationToken);
        return new CreatedIntegrationKey(id, text.Reveal());
    }

    private async Task RefuseUnavailableAsync(string name, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await keys.CountActiveAsync(now, cancellationToken) >= IntegrationKey.MaxActive)
        {
            throw new ConflictException(ConflictException.IntegrationKeyLimit);
        }

        if (await keys.ActiveNameExistsAsync(name, now, cancellationToken))
        {
            throw new ConflictException(ConflictException.IntegrationKeyNameTaken);
        }
    }
}
