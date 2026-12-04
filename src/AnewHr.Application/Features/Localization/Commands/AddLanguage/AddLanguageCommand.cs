using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Localization;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Localization.Commands.AddLanguage;

/// <summary>
/// An Administrator adds a language by its tag and its own name (spec 0006, Requirement 2, AC-2). A tag
/// removed before comes back with every translation saved for it (BR-12e, AC-8).
/// </summary>
public sealed record AddLanguageCommand(string Tag, string Name) : IRequest<AddLanguageResponse>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record AddLanguageResponse(string Tag);

/// <summary>Spec 0006, AC-2. Messages are stable codes; the web app translates them.</summary>
public sealed class AddLanguageCommandValidator : AbstractValidator<AddLanguageCommand>
{
    public AddLanguageCommandValidator()
    {
        RuleFor(c => c.Tag)
            .Cascade(CascadeMode.Stop)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("validation.required")
            .Must(t => LanguageTag.TryNormalize(t, out _)).WithMessage("validation.language-tag")
            .Must(t => LanguageTag.TryNormalize(t, out string tag) && !LanguageTag.IsRightToLeft(tag)).WithMessage("validation.language-rtl");
        RuleFor(c => c.Name)
            .Cascade(CascadeMode.Stop)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("validation.required")
            .Must(n => n.Trim().Length <= Language.NameMaxLength).WithMessage("validation.too-long");
    }
}

public sealed class AddLanguageCommandHandler(ICurrentUser currentUser, ILanguageRepository languages, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    : IRequestHandler<AddLanguageCommand, AddLanguageResponse>
{
    public Task<AddLanguageResponse> Handle(AddLanguageCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = LanguageScope.TenantOf(currentUser);
        LanguageTag.TryNormalize(request.Tag, out string tag);
        return unitOfWork.InTransactionAsync(async ct =>
        {
            // Two additions of one tag wait for each other; the second finds the first (the key settles the rest).
            await languages.LockOrganizationAsync(tenantId, ct);
            DateTimeOffset now = timeProvider.GetUtcNow();
            Language? existing = await languages.FindAsync(tag, ct);
            if (existing is { IsActive: true })
            {
                throw new ConflictException(ConflictException.LanguageTagTaken);
            }

            if (existing is not null)
            {
                existing.Restore(request.Name, now);
            }
            else
            {
                languages.Add(Language.Add(Guid.CreateVersion7(now), tenantId, tag, request.Name, now));
            }

            try
            {
                await unitOfWork.SaveChangesAsync(ct);
            }
            catch (ConflictException)
            {
                throw new ConflictException(ConflictException.LanguageTagTaken);
            }

            return new AddLanguageResponse(tag);
        }, cancellationToken);
    }
}
