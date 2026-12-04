using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Localization;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Localization.Commands.MakeDefault;

/// <summary>Makes an offered language the organization's default (spec 0006, Requirement 5, AC-6).</summary>
public sealed record MakeDefaultCommand(string Tag) : IRequest<MakeDefaultResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record MakeDefaultResponse;

public sealed class MakeDefaultCommandHandler(ICurrentUser currentUser, ILanguageRepository languages, IUnitOfWork unitOfWork)
    : IRequestHandler<MakeDefaultCommand, MakeDefaultResponse>
{
    public Task<MakeDefaultResponse> Handle(MakeDefaultCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = LanguageScope.TenantOf(currentUser);
        string tag = LanguageScope.TagOrNotFound(request.Tag);
        return unitOfWork.InTransactionAsync(async ct =>
        {
            // Held until commit: a parallel removal waits here, then reads this language as the default (AC-6).
            await languages.LockOrganizationAsync(tenantId, ct);
            Language language = await languages.FindAsync(tag, ct) is { IsActive: true } found ? found : throw new NotFoundException();
            if (language.IsDefault)
            {
                return new MakeDefaultResponse();
            }

            // The old default is cleared and saved first: the one-default index checks each row as it is written.
            if (await languages.FindDefaultAsync(ct) is { } previous)
            {
                previous.ClearDefault();
                await unitOfWork.SaveChangesAsync(ct);
            }

            language.MakeDefault();
            await unitOfWork.SaveChangesAsync(ct);
            return new MakeDefaultResponse();
        }, cancellationToken);
    }
}
