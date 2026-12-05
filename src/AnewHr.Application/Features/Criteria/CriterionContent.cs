using AnewHr.Domain.Recruiting;
using FluentValidation;

namespace AnewHr.Application.Features.Criteria;

/// <summary>The fields HR writes on a criterion: what Add and Edit share (spec 0009, Requirement 2).</summary>
public interface ICriterionContent
{
    string Text { get; }

    string Type { get; }

    string Note { get; }
}

/// <summary>
/// Spec 0009, Requirement 2 (AC-2): the text 1–200 characters (code points, since spec 0014 review round 1 L-5) after trimming and on one line, the note
/// 1–500 characters after trimming, the type <c>Required</c> or <c>Preferred</c>. Messages are stable
/// codes; the web app translates them (BR-12). A duplicate text needs the position: the domain checks it.
/// </summary>
public static class CriterionContentRules
{
    /// <summary>Line breaks of every kind: a criterion text is one line.</summary>
    private static readonly char[] LineBreaks = [(char)0x0A, (char)0x0D, (char)0x0B, (char)0x0C, (char)0x85, (char)0x2028, (char)0x2029];

    public static void Apply<T>(AbstractValidator<T> validator)
        where T : ICriterionContent
    {
        validator.RuleFor(c => c.Text)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("validation.required")
            .Must(t => t is null || CodePoints(t.Trim()) <= Criterion.TextMaxLength).WithMessage("validation.too-long")
            .Must(t => t is null || t.Trim().IndexOfAny(LineBreaks) < 0).WithMessage("validation.single-line");
        validator.RuleFor(c => c.Type)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("validation.required")
            .Must(t => string.IsNullOrWhiteSpace(t) || TryParseType(t, out _)).WithMessage("criteria.type-invalid");
        validator.RuleFor(c => c.Note)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("validation.required")
            .Must(n => n is null || CodePoints(n.Trim()) <= Criterion.VerifiabilityNoteMaxLength).WithMessage("validation.too-long");
    }

    /// <summary>Characters as the database counts them (code points), not UTF-16 units (Known traps; spec 0014 review round 1, L-5).</summary>
    private static int CodePoints(string text) => text.EnumerateRunes().Count();

    /// <summary>Exactly a type's name: no number, no other letter case (enum parsing would take "0" or "required").</summary>
    public static bool TryParseType(string? value, out CriterionType type)
    {
        foreach (CriterionType candidate in Enum.GetValues<CriterionType>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.Ordinal))
            {
                type = candidate;
                return true;
            }
        }

        type = default;
        return false;
    }

    public static CriterionType ParseType(string value) =>
        TryParseType(value, out CriterionType type) ? type : throw new ArgumentException("Not a criterion type; the validator refuses it first.", nameof(value));
}
