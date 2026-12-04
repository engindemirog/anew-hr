using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Localization;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Localization.Commands.RemoveLanguage;

/// <summary>
/// Removes a language from every switch (spec 0006, Requirement 4, AC-8). Its translations stay for a
/// later return (BR-12e); the people who chose it see the default from their next screen on. Never
/// English nor the default (BR-12c, AC-6).
/// </summary>
public sealed record RemoveLanguageCommand(string Tag) : IRequest<RemoveLanguageResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record RemoveLanguageResponse;

public sealed class RemoveLanguageCommandHandler(ICurrentUser currentUser, ILanguageRepository languages, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : IRequestHandler<RemoveLanguageCommand, RemoveLanguageResponse>
{
    public Task<RemoveLanguageResponse> Handle(RemoveLanguageCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = LanguageScope.TenantOf(currentUser);
        string tag = LanguageScope.TagOrNotFound(request.Tag);
        return unitOfWork.InTransactionAsync(async ct =>
        {
            // Held until commit: a parallel "make default" waits here, so the language read next is what
            // it left, and the one default is never the language removed (AC-6).
            await languages.LockOrganizationAsync(tenantId, ct);
            Language language = await languages.FindAsync(tag, ct) is { IsActive: true } found ? found : throw new NotFoundException();
            if (!language.CanBeRemoved)
            {
                throw new ConflictException(ConflictException.DefaultOrEnglish);
            }

            language.Remove(timeProvider.GetUtcNow());

            // One lock order on every path: organization, the language row, then the users (docs/conventions.md).
            await unitOfWork.SaveChangesAsync(ct);
            await languages.MoveUsersToDefaultAsync(tag, ct);
            return new RemoveLanguageResponse();
        }, cancellationToken);
    }
}
