using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Me.Commands.SetMyLanguage;

/// <summary>A signed-in person's language choice follows their account to any browser (spec 0006, AC-7).</summary>
public sealed record SetMyLanguageCommand(string Tag) : IRequest<SetMyLanguageResponse>, ISecuredRequest
{
    public string[] Roles => Common.Security.Roles.AnySignedIn;
}

public sealed record SetMyLanguageResponse;

public sealed class SetMyLanguageCommandHandler(ICurrentUser currentUser, IUserRepository users, ILanguageRepository languages, IUnitOfWork unitOfWork)
    : IRequestHandler<SetMyLanguageCommand, SetMyLanguageResponse>
{
    public Task<SetMyLanguageResponse> Handle(SetMyLanguageCommand request, CancellationToken cancellationToken)
    {
        Guid userId = currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        if (!LanguageTag.TryNormalize(request.Tag, out string tag))
        {
            throw new ConflictException(ConflictException.LanguageNotFound);
        }

        return unitOfWork.InTransactionAsync(async ct =>
        {
            // The language row, then the user (plan A-1): a removal in progress is waited for and then seen;
            // a removal that starts now waits for this choice and moves it with the others (AC-8).
            if (!await languages.HoldActiveAsync(tenantId, tag, ct))
            {
                throw new ConflictException(ConflictException.LanguageNotFound);
            }

            User user = await users.FindAsync(userId, ct) ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
            user.ChooseLanguage(tag);
            await unitOfWork.SaveChangesAsync(ct);
            return new SetMyLanguageResponse();
        }, cancellationToken);
    }
}
