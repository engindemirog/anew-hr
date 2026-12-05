using AnewHr.Domain.Recruiting;
using FluentValidation;

namespace AnewHr.Application.Features.Candidates;

/// <summary>
/// The field rules of spec 0010, Requirement 2 (AC-3), in one place. Messages are stable codes the web app
/// translates (BR-12); a refused value is never echoed back (S3): an error names the field and the code only.
/// </summary>
public static class CandidateContentRules
{
    private const string PhoneCharacters = "0123456789 +-()";

    public static bool IsBlank(string? value) => string.IsNullOrWhiteSpace(value);

    /// <summary>Trimmed: one <c>@</c> with text either side and no spaces (plan 0010, Risks, E-mail rule).</summary>
    public static bool IsEmail(string value)
    {
        string trimmed = value.Trim();
        int at = trimmed.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == trimmed.LastIndexOf('@') && at < trimmed.Length - 1 && !trimmed.Any(char.IsWhiteSpace);
    }

    /// <summary>Trimmed: 7 to 20 characters of digits, spaces, <c>+</c>, <c>-</c>, <c>(</c>, <c>)</c>, with at least 7 digits.</summary>
    public static bool IsPhone(string value)
    {
        string trimmed = value.Trim();
        return trimmed.Length is >= Candidate.PhoneMinLength and <= Candidate.PhoneMaxLength
            && trimmed.All(c => PhoneCharacters.Contains(c, StringComparison.Ordinal))
            && trimmed.Count(char.IsAsciiDigit) >= Candidate.PhoneMinDigits;
    }

    /// <summary>Exactly a value's name: no number, no other letter case (enum parsing would take "0" or "email").</summary>
    public static bool TryParse<T>(string? value, out T parsed)
        where T : struct, Enum
    {
        foreach (T candidate in Enum.GetValues<T>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.Ordinal))
            {
                parsed = candidate;
                return true;
            }
        }

        parsed = default;
        return false;
    }

    public static T Parse<T>(string value)
        where T : struct, Enum =>
        TryParse(value, out T parsed) ? parsed : throw new ArgumentException($"Not a {typeof(T).Name}; the validator refuses it first.", nameof(value));

    /// <summary>
    /// A consent date (Requirements 2 and 5): given, a <c>yyyy-MM-dd</c> date, not in the future (UTC) and not
    /// more than two years back; today and exactly two years back are accepted.
    /// </summary>
    public static void ConsentDate<T>(IRuleBuilderInitial<T, string?> rule, TimeProvider timeProvider) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(d => !IsBlank(d)).WithMessage("validation.required")
            .Must(d => CandidateDates.TryParse(d, out _)).WithMessage("validation.date")
            .Must(d => CandidateDates.Parse(d!) <= CandidateDates.Today(timeProvider)).WithMessage("candidates.date-future")
            .Must(d => CandidateDates.Parse(d!) >= CandidateDates.EarliestConsent(CandidateDates.Today(timeProvider))).WithMessage("candidates.date-too-old");
}
