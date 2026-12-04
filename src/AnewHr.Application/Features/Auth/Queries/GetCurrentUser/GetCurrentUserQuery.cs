using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Localization;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Auth.Queries.GetCurrentUser;

/// <summary>The signed-in person's name, organization and role (spec 0002, Requirement 4), and the language they see (spec 0006, AC-7).</summary>
public sealed record GetCurrentUserQuery : IRequest<GetCurrentUserResponse>, ISecuredRequest
{
    public string[] Roles => Common.Security.Roles.AnySignedIn;
}

/// <param name="Language">Their own choice while the organization offers it, else the organization's default.</param>
public sealed record GetCurrentUserResponse(string FullName, string Email, Role Role, string OrganizationName, string Language);

public sealed class GetCurrentUserQueryHandler(ICurrentUser currentUser, IUserRepository users, ITenantRepository tenants, ILanguageRepository languages)
    : IRequestHandler<GetCurrentUserQuery, GetCurrentUserResponse>
{
    public async Task<GetCurrentUserResponse> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        string organization = (await tenants.FindAsync(user.TenantId, cancellationToken))?.Name ?? string.Empty;
        string language = user.PreferredLanguage is { } own && await languages.FindAsync(own, cancellationToken) is { IsActive: true }
            ? own
            : (await languages.FindDefaultAsync(cancellationToken))?.Tag ?? LanguageTag.English;
        return new GetCurrentUserResponse(user.FullName, user.Email, user.Role, organization, language);
    }
}
