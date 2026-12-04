using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Localization;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Localization;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Localization.Queries.GetTranslations;

/// <summary>The translation screen of an added language (spec 0006, AC-3): every product text, its English original, "n of m".</summary>
public sealed record GetTranslationsQuery(string Tag) : IRequest<GetTranslationsResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record TranslationEntry(string Key, string English, string? Text);

public sealed record GetTranslationsResponse(string Tag, string Name, int Translated, int Total, IReadOnlyList<TranslationEntry> Entries);

public sealed class GetTranslationsQueryHandler(ILanguageRepository languages, ITranslationRepository translations, ITextCatalogue catalogue)
    : IRequestHandler<GetTranslationsQuery, GetTranslationsResponse>
{
    public async Task<GetTranslationsResponse> Handle(GetTranslationsQuery request, CancellationToken cancellationToken)
    {
        string tag = LanguageScope.TagOrNotFound(request.Tag);
        Language language = await languages.FindAsync(tag, cancellationToken) is { IsActive: true, IsBuiltIn: false } found ? found : throw new NotFoundException();
        IReadOnlyDictionary<string, string> texts = await translations.TextsAsync(tag, cancellationToken);
        List<TranslationEntry> entries = catalogue.English.Select(e => new TranslationEntry(e.Key, e.Value, texts.GetValueOrDefault(e.Key))).ToList();
        return new GetTranslationsResponse(language.Tag, language.Name, entries.Count(e => e.Text is not null), entries.Count, entries);
    }
}
