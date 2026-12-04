using AnewHr.Application.Common.Localization;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Localization;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Localization.Queries.GetLanguageOverview;

/// <summary>The Languages screen (spec 0006, AC-1, AC-2; plan A-3): each language with its translated count.</summary>
public sealed record GetLanguageOverviewQuery : IRequest<GetLanguageOverviewResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

/// <param name="Translated">How many product texts the language has; none for a built-in, whose texts ship with the product.</param>
public sealed record LanguageOverviewItem(string Tag, string Name, bool IsDefault, bool IsBuiltIn, int? Translated, bool CanBeRemoved);

public sealed record GetLanguageOverviewResponse(int Total, IReadOnlyList<LanguageOverviewItem> Languages);

public sealed class GetLanguageOverviewQueryHandler(ILanguageRepository languages, ITranslationRepository translations, ITextCatalogue catalogue)
    : IRequestHandler<GetLanguageOverviewQuery, GetLanguageOverviewResponse>
{
    public async Task<GetLanguageOverviewResponse> Handle(GetLanguageOverviewQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<Language> offered = await languages.ListActiveAsync(cancellationToken);
        IReadOnlyDictionary<string, IReadOnlyList<string>> keys = await translations.KeysByLanguageAsync(cancellationToken);
        return new GetLanguageOverviewResponse(
            catalogue.English.Count,
            offered.Select(l => new LanguageOverviewItem(
                l.Tag,
                l.Name,
                l.IsDefault,
                l.IsBuiltIn,
                l.IsBuiltIn ? null : keys.GetValueOrDefault(l.Tag, []).Count(catalogue.English.ContainsKey),
                l.CanBeRemoved)).ToList());
    }
}
