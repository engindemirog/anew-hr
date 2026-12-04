using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Localization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Localization.Queries.GetTexts;

/// <summary>
/// The texts of an added language, key → text, with their version for the ETag (spec 0006, AC-3, AC-5).
/// English and Turkish ship with the web app and are not served here. Anonymous on purpose: product
/// texts are not secret, and Sign in shows them (docs/security.md).
/// </summary>
public sealed record GetTextsQuery(string Tag) : IRequest<GetTextsResponse>, IAnonymousRequest;

public sealed record GetTextsResponse(string Version, IReadOnlyDictionary<string, string> Texts);

public sealed class GetTextsQueryHandler(ICurrentUser currentUser, IPublicLanguageDirectory directory)
    : IRequestHandler<GetTextsQuery, GetTextsResponse>
{
    public async Task<GetTextsResponse> Handle(GetTextsQuery request, CancellationToken cancellationToken)
    {
        string tag = LanguageScope.TagOrNotFound(request.Tag);
        Guid tenantId = currentUser.TenantId ?? await directory.InstallationTenantAsync(cancellationToken) ?? throw new NotFoundException();
        Language language = await directory.FindActiveAsync(tenantId, tag, cancellationToken) is { IsBuiltIn: false } found ? found : throw new NotFoundException();
        return new GetTextsResponse(language.Version, await directory.TextsAsync(tenantId, tag, cancellationToken));
    }
}
