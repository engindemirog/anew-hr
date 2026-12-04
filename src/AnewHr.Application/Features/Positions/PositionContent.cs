using AnewHr.Domain.Recruiting;
using FluentValidation;

namespace AnewHr.Application.Features.Positions;

/// <summary>The fields HR writes on a position: what Create and Edit share (spec 0008, Requirement 2).</summary>
public interface IPositionContent
{
    string Title { get; }

    string Unit { get; }

    Guid? HiringManagerId { get; }

    string PostingText { get; }
}

/// <summary>
/// Spec 0008, AC-3: title 1–150 and unit 1–100 characters after trimming, posting text at most 20,000
/// characters as written. Messages are stable codes; the web app translates them (BR-12). Whether the
/// hiring manager is eligible needs the database: the handler checks it.
/// </summary>
public static class PositionContentRules
{
    public static void Apply<T>(AbstractValidator<T> validator)
        where T : IPositionContent
    {
        validator.RuleFor(c => c.Title)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("validation.required")
            .Must(t => t is null || t.Trim().Length <= Position.TitleMaxLength).WithMessage("validation.too-long");
        validator.RuleFor(c => c.Unit)
            .Must(u => !string.IsNullOrWhiteSpace(u)).WithMessage("validation.required")
            .Must(u => u is null || u.Trim().Length <= Position.UnitMaxLength).WithMessage("validation.too-long");
        validator.RuleFor(c => c.PostingText)
            .Must(p => (p ?? string.Empty).Length <= Position.PostingTextMaxLength).WithMessage("validation.too-long");
    }
}
