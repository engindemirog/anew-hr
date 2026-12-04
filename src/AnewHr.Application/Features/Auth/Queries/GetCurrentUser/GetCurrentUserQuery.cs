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
/// <param name="LanguageChosen">
/// Whether <paramref name="Language"/> is their own choice. When it is not, the web app adopts the language
/// the browser was showing at sign-in and saves it to the account (plan 0006, A-19; VERIFY round 1, F-7).
/// </param>
public sealed record GetCurrentUserResponse(string FullName, string Email, Role Role, string OrganizationName, string Language, bool LanguageChosen);

public sealed class GetCurrentUserQueryHandler(ICurrentUser currentUser, IUserRepository users, ITenantRepository tenants, ILanguageRepository languages)
    : IRequestHandler<GetCurrentUserQuery, GetCurrentUserResponse>
{
    public async Task<GetCurrentUserResponse> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        string organization = (await tenants.FindAsync(user.TenantId, cancellationToken))?.Name ?? string.Empty;
        bool chosen = user.PreferredLanguage is { } own && await languages.FindAsync(own, cancellationToken) is { IsActive: true };
        string language = chosen
            ? user.PreferredLanguage!
            : (await languages.FindDefaultAsync(cancellationToken))?.Tag ?? LanguageTag.English;
        return new GetCurrentUserResponse(user.FullName, user.Email, user.Role, organization, language, chosen);
    }
}
