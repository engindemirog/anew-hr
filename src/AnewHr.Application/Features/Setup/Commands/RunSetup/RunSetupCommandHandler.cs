using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using AnewHr.Domain.Tenancy;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Setup.Commands.RunSetup;

public sealed class RunSetupCommandHandler(
    ITenantRepository tenants,
    IUserRepository users,
    ILanguageRepository languages,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<RunSetupCommand, RunSetupResponse>
{
    public async Task<RunSetupResponse> Handle(RunSetupCommand request, CancellationToken cancellationToken)
    {
        if (await tenants.AnyAsync(cancellationToken))
        {
            throw new ConflictException(ConflictException.SetupAlreadyDone);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        var tenant = new Tenant(Guid.CreateVersion7(now), request.OrganizationName.Trim(), now);
        var administrator = new User(
            Guid.CreateVersion7(now),
            tenant.Id,
            request.FullName.Trim(),
            request.Email.Trim(),
            passwordHasher.Hash(request.Password),
            Role.Admin,
            now);

        tenants.AddFirstTenant(tenant);
        users.Add(administrator);

        // Spec 0006, AC-1: the organization starts with English, its default, and Turkish.
        foreach (Language language in Language.BuiltIns(tenant.Id, now))
        {
            languages.Add(language);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException)
        {
            // A concurrent setup claimed the installation first (AC-2).
            throw new ConflictException(ConflictException.SetupAlreadyDone);
        }

        return new RunSetupResponse(tenant.Id);
    }
}
