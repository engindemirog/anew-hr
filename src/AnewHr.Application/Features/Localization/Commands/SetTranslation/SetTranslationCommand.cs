using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Localization;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Localization;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Localization.Commands.SetTranslation;

/// <summary>
/// Saves an added language's text for one product key; an empty text clears it (spec 0006,
/// Requirement 3, AC-3, AC-4). Stored and shown as plain text only.
/// </summary>
public sealed record SetTranslationCommand(string Tag, string Key, string Text) : IRequest<SetTranslationResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record SetTranslationResponse;

/// <summary>Spec 0006, AC-4: at most 1000 characters, and the placeholders of the English original.</summary>
public sealed class SetTranslationCommandValidator : AbstractValidator<SetTranslationCommand>
{
    public SetTranslationCommandValidator(ITextCatalogue catalogue)
    {
        RuleFor(c => c.Text)
            .Cascade(CascadeMode.Stop)
            .Must(t => (t ?? string.Empty).Trim().Length <= Translation.TextMaxLength).WithMessage("validation.too-long")
            .Must(t => string.IsNullOrWhiteSpace(t) || Placeholders.IsPlainText(t)).WithMessage("validation.translation-syntax")
            .Must((command, text) =>
                string.IsNullOrWhiteSpace(text)
                || command.Key is null
                || !catalogue.English.TryGetValue(command.Key, out string? english)
                || Placeholders.Match(english, text))
            .WithMessage("validation.placeholders");
    }
}

public sealed class SetTranslationCommandHandler(
    ICurrentUser currentUser,
    ILanguageRepository languages,
    ITranslationRepository translations,
    ITextCatalogue catalogue,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<SetTranslationCommand, SetTranslationResponse>
{
    public async Task<SetTranslationResponse> Handle(SetTranslationCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = LanguageScope.TenantOf(currentUser);
        string tag = LanguageScope.TagOrNotFound(request.Tag);
        Language language = await languages.FindAsync(tag, cancellationToken) is { IsActive: true, IsBuiltIn: false } found ? found : throw new NotFoundException();
        if (request.Key is null || !catalogue.English.ContainsKey(request.Key))
        {
            throw new NotFoundException();
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        string text = (request.Text ?? string.Empty).Trim();
        Translation? existing = await translations.FindAsync(tag, request.Key, cancellationToken);
        if (text.Length == 0)
        {
            if (existing is not null)
            {
                translations.Remove(existing);
            }
        }
        else if (existing is not null)
        {
            existing.Change(text, now);
        }
        else
        {
            translations.Add(new Translation(Guid.CreateVersion7(now), tenantId, tag, request.Key, text, now));
        }

        language.Touch(now); // the language's texts have a new version: the next screen fetches them (AC-3)
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new SetTranslationResponse();
    }
}
