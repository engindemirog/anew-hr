using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Localization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Localization.Queries.ListLanguages;

/// <summary>
/// The languages every switch offers, Setup and Sign in included (spec 0006, AC-2, AC-9): the signed-in
/// person's organization, or else the installation's. Before setup, the built-ins with English as default.
/// Anonymous on purpose: language names are not secret (docs/security.md).
/// </summary>
public sealed record ListLanguagesQuery : IRequest<ListLanguagesResponse>, IAnonymousRequest;

public sealed record LanguageItem(string Tag, string Name, bool IsDefault, bool IsBuiltIn);

public sealed record ListLanguagesResponse(IReadOnlyList<LanguageItem> Languages);

public sealed class ListLanguagesQueryHandler(ICurrentUser currentUser, IPublicLanguageDirectory directory)
    : IRequestHandler<ListLanguagesQuery, ListLanguagesResponse>
{
    public async Task<ListLanguagesResponse> Handle(ListLanguagesQuery request, CancellationToken cancellationToken)
    {
        Guid? tenantId = currentUser.TenantId ?? await directory.InstallationTenantAsync(cancellationToken);
        IReadOnlyList<Language> languages = tenantId is { } id
            ? await directory.ListActiveAsync(id, cancellationToken)
            : Language.BuiltIns(Guid.Empty, DateTimeOffset.UnixEpoch);
        return new ListLanguagesResponse(languages.Select(l => new LanguageItem(l.Tag, l.Name, l.IsDefault, l.IsBuiltIn)).ToList());
    }
}
