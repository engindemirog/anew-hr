using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AnewHr.Application.Common.Documents;

namespace AnewHr.Application.Features.CandidateCvs;

/// <summary>The candidate's own recorded data the masking looks for (spec 0015, Clarify, The masked evidence text).</summary>
public sealed record CvIdentity(string FullName, string? Email, string? Phone)
{
    /// <summary>Personal data: never in a log line (AC-9).</summary>
    public override string ToString() => nameof(CvIdentity);
}

/// <summary>
/// Makes the masked evidence text of a CV (spec 0015, Requirement 4; S2, S7): deterministic redaction, no engine and no
/// guessing, so the same text and the same candidate data always give the same result. Replaced, each by the marker of
/// its kind: a line labelled with a personal detail and an address line (whole), e-mail addresses, links and
/// <c>@handles</c>, phone numbers (and the recorded phone wherever it appears), and the recorded name and each of its
/// parts of two or more letters as whole words, ignoring case and Turkish and Latin diacritics. Everything else stays as
/// written (BR-12c). Over-redaction is accepted, under-redaction is not; identity in other free text stays a known
/// residual risk (backlog B-3).
/// </summary>
public static partial class EvidenceRedactor
{
    /// <summary>The version of these rules; stored with each CV so masking can be rerun from the original when they change.</summary>
    public const int RedactionVersion = 1;

    public const string NameMarker = "[name]";
    public const string EmailMarker = "[e-mail]";
    public const string PhoneMarker = "[phone]";
    public const string LinkMarker = "[link]";
    public const string AddressMarker = "[address]";
    public const string PersonalDetailMarker = "[personal detail]";

    private const RegexOptions Options = RegexOptions.CultureInvariant;

    /// <summary>The masked text of every section, in order, each keeping its number (its page, BR-02).</summary>
    public static IReadOnlyList<CvSection> Redact(IReadOnlyList<CvSection> sections, CvIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(identity);
        Regex? name = NamePattern(identity.FullName);
        string? phoneDigits = PhoneCore(identity.Phone);
        return [.. sections.Select(s => new CvSection(s.Number, RedactText(s.Text, identity, name, phoneDigits)))];
    }

    /// <summary>The masked form of one text, line by line.</summary>
    public static string RedactText(string text, CvIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return RedactText(text, identity, NamePattern(identity.FullName), PhoneCore(identity.Phone));
    }

    private static string RedactText(string text, CvIdentity identity, Regex? name, string? phoneDigits)
    {
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = RedactLine(lines[i], identity, name, phoneDigits);
        }

        return string.Join('\n', lines);
    }

    private static string RedactLine(string line, CvIdentity identity, Regex? name, string? phoneDigits)
    {
        if (line.Length == 0)
        {
            return line;
        }

        string folded = Fold(line).Text;
        string indent = line[..(line.Length - line.TrimStart().Length)];
        if (IsPersonalDetailLine(folded))
        {
            return indent + PersonalDetailMarker;
        }

        if (IsAddressLine(line, folded))
        {
            return indent + AddressMarker;
        }

        string masked = line;
        if (!string.IsNullOrWhiteSpace(identity.Email))
        {
            masked = masked.Replace(identity.Email.Trim(), EmailMarker, StringComparison.OrdinalIgnoreCase);
        }

        masked = EmailPattern().Replace(masked, EmailMarker);
        masked = SchemeLinkPattern().Replace(masked, LinkMarker);
        masked = WwwLinkPattern().Replace(masked, LinkMarker);
        masked = KnownSiteLinkPattern().Replace(masked, LinkMarker);
        masked = PathLinkPattern().Replace(masked, LinkMarker);
        masked = BareDomainPattern().Replace(masked, LinkMarker);
        masked = HandlePattern().Replace(masked, LinkMarker);
        if (phoneDigits is not null)
        {
            masked = DigitRunPattern().Replace(masked, m => Digits(m.Value).Contains(phoneDigits, StringComparison.Ordinal) ? PhoneMarker : m.Value);
        }

        masked = InternationalPhonePattern().Replace(masked, m => DigitCount(m.Value) >= 7 ? PhoneMarker : m.Value);
        masked = TurkishPhonePattern().Replace(masked, PhoneMarker);
        masked = TurkishMobilePattern().Replace(masked, PhoneMarker);
        masked = GroupedPhonePattern().Replace(masked, PhoneMarker);
        return name is null ? masked : ReplaceFolded(masked, name, NameMarker);
    }

    // ---- Lines replaced whole -------------------------------------------------------------------------------------

    /// <summary>
    /// Labels of a personal detail, folded (lower case, no diacritics, Turkish i). A label that is also an ordinary word
    /// (<c>age</c>, <c>health</c>, <c>yas</c>) counts only followed by a separator; a specific one also followed by a space.
    /// </summary>
    private static readonly string[] SeparatedLabels =
    [
        "dogum tarihi", "dogum yeri", "dogum yili", "dogum", "yas", "cinsiyet", "cinsiyeti", "medeni hal", "medeni hali",
        "medeni durum", "medeni durumu", "uyruk", "uyrugu", "uyrugum", "milliyet", "vatandaslik", "askerlik",
        "askerlik durumu", "askerlik hizmeti", "ehliyet", "ehliyet sinifi", "surucu belgesi", "din", "dini", "saglik",
        "saglik durumu", "engel durumu", "engellilik", "engelli", "fotograf", "foto", "kan grubu", "kimlik no",
        "tc kimlik no", "tc kimlik", "t.c. kimlik no", "t.c. kimlik", "tckn", "nufus",
        "date of birth", "birth date", "birthdate", "birthday", "dob", "d.o.b.", "d.o.b", "born", "place of birth",
        "birthplace", "age", "gender", "sex", "marital status", "nationality", "citizenship", "military service",
        "military status", "military", "driving licence", "driving license", "driver's license", "driver's licence",
        "drivers license", "drivers licence", "religion", "health", "health status", "disability", "photo", "photograph",
        "blood type", "national id", "id number",
    ];

    private static readonly string[] SpacedLabels =
    [
        "dogum tarihi", "dogum yeri", "medeni hal", "medeni hali", "medeni durumu", "askerlik durumu", "askerlik hizmeti",
        "ehliyet sinifi", "surucu belgesi", "saglik durumu", "kan grubu",
        "date of birth", "place of birth", "marital status", "military service", "military status", "driving licence",
        "driving license", "driver's license", "driver's licence", "blood type",
    ];

    private static readonly Regex PersonalDetailAtStart = new(
        @"^[\s\-–—•*·▪●►]*(?:" + Alternation(SeparatedLabels) + @")\s*(?:[:：|\t]|-\s|–|—)"
        + "|" + @"^[\s\-–—•*·▪●►]*(?:" + Alternation(SpacedLabels) + @")\s+\S",
        Options);

    private static readonly Regex PersonalDetailInside = new(
        @"(?<![\p{L}\p{N}])(?:" + Alternation(SeparatedLabels) + @")\s*[:：]",
        Options);

    private static bool IsPersonalDetailLine(string folded) =>
        PersonalDetailAtStart.IsMatch(folded) || PersonalDetailInside.IsMatch(folded);

    /// <summary>Address markers, folded, as whole words (spec 0015, Clarify): Turkish and English street, building and door words.</summary>
    private static readonly string[] AddressWords =
    [
        "mahallesi", "mah.", "mh.", "caddesi", "cad.", "cd.", "sokak", "sokagi", "sk.", "sok.", "bulvari", "blv.",
        "apartmani", "apt", "apt.", "daire", "street", "st.", "avenue", "ave.", "road", "rd.",
    ];

    private static readonly Regex AddressLine = new(
        @"(?<![\p{L}\p{N}])(?:" + Alternation(AddressWords) + @")(?![\p{L}\p{N}])"
        + @"|(?<![\p{L}\p{N}])no\s*:\s*\d"
        + @"|(?<![\p{L}\p{N}])kat\s*:\s*\d"
        + @"|^[\s\-–—•*·▪●►]*(?:adres|adresi|ev adresi|address|home address)\s*(?:[:：|\t]|-\s|–|—)",
        Options);

    /// <summary>
    /// A postcode beside a place, on the original text (a place name is capitalized): a five-digit code before or after a
    /// capitalized word (<c>34710 Kadıköy</c>, <c>Istanbul, 34710</c>, <c>Springfield, IL 62704</c>), or a United Kingdom
    /// postcode (<c>SW1A 1AA</c>).
    /// </summary>
    [GeneratedRegex(@"(?<![\p{N}.,])\d{5}(?![\p{N}.,])\s*[,/]?\s*\p{Lu}\p{L}{2,}|\p{Lu}\p{L}{2,}\s*[,/]?\s*(?:[A-Z]{2}\s+)?\d{5}(?![\p{N}.,])|(?<![\p{L}\p{N}])[A-Z]{1,2}\d[A-Z\d]?\s?\d[A-Z]{2}(?![\p{L}\p{N}])", Options)]
    private static partial Regex PostcodePattern();

    private static bool IsAddressLine(string original, string folded) =>
        AddressLine.IsMatch(folded) || PostcodePattern().IsMatch(original);

    // ---- Contact data and links -----------------------------------------------------------------------------------

    [GeneratedRegex(@"[\p{L}\p{N}._%+\-]+@[\p{L}\p{N}\-]+(?:\.[\p{L}\p{N}\-]+)*\.\p{L}{2,}", Options)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"(?i)\b(?:https?|ftp)://[^\s<>()\[\]""]+[^\s<>()\[\]"".,;:!?]", Options)]
    private static partial Regex SchemeLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/])www\.[^\s<>()\[\]""]+[^\s<>()\[\]"".,;:!?]", Options)]
    private static partial Regex WwwLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)?(?:linkedin|github|gitlab|bitbucket|behance|dribbble|medium|twitter|x|instagram|facebook|stackoverflow|kaggle|youtube|t)\.(?:com|me|io|co)(?:/[^\s<>()\[\]""]*[^\s<>()\[\]"".,;:!?])?(?![\p{L}\p{N}])", Options)]
    private static partial Regex KnownSiteLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)+(?:com|net|org|io|dev|me|co|tr|info|biz|app|ai|edu|gov|uk|de|eu|page|site|xyz)(?:\.[a-z]{2})?/[^\s<>()\[\]""]*[^\s<>()\[\]"".,;:!?]?", Options)]
    private static partial Regex PathLinkPattern();

    /// <summary>A bare personal domain in lower case (<c>ayse.dev</c>); a skill written in capitals (<c>ASP.NET</c>) is not a link.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)+(?:com|net|org|io|dev|me|info|app|page|site|xyz)(?:\.tr)?(?![\p{L}\p{N}/@])", Options)]
    private static partial Regex BareDomainPattern();

    [GeneratedRegex(@"(?<![\p{L}\p{N}._%+\-@/\[])@[A-Za-z0-9_](?:[A-Za-z0-9_.]*[A-Za-z0-9_])?", Options)]
    private static partial Regex HandlePattern();

    // ---- Phone numbers (at least 7 digits) ------------------------------------------------------------------------

    /// <summary>A run of digits with phone separators, for finding the recorded phone in any spelling.</summary>
    [GeneratedRegex(@"\+?\(?\d[\d\s().\-/]*\d\)?", Options)]
    private static partial Regex DigitRunPattern();

    /// <summary><c>+90 532 123 45 67</c>, <c>+90 (532) 123-45-67</c>, <c>+44 20 7946 0958</c>, <c>+4915112345678</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}+])\+\s?\d{1,3}(?:[\s.\-]?\(?\d{1,4}\)?){1,6}(?![\p{L}\p{N}])", Options)]
    private static partial Regex InternationalPhonePattern();

    /// <summary><c>0532 123 45 67</c>, <c>0 (532) 123 45 67</c>, <c>0532.123.45.67</c>, <c>0532-123-45-67</c>, <c>05321234567</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])0\s?\(?\d{3}\)?[\s.\-]?\d{3}[\s.\-]?\d{2}[\s.\-]?\d{2}(?![\p{L}\p{N}])", Options)]
    private static partial Regex TurkishPhonePattern();

    /// <summary>A Turkish mobile number without its leading 0: <c>532 123 45 67</c>, <c>(532) 123 4567</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])\(?5\d{2}\)?[\s.\-]?\d{3}[\s.\-]?\d{2}[\s.\-]?\d{2}(?![\p{L}\p{N}])", Options)]
    private static partial Regex TurkishMobilePattern();

    /// <summary>Three, three and four digits: <c>(212) 555-0147</c>, <c>212.555.0147</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])\(?\d{3}\)?[\s.\-]\d{3}[\s.\-]\d{4}(?![\p{L}\p{N}])", Options)]
    private static partial Regex GroupedPhonePattern();

    private static string Digits(string value) => new([.. value.Where(char.IsAsciiDigit)]);

    private static int DigitCount(string value) => value.Count(char.IsAsciiDigit);

    /// <summary>The recorded phone's digits to look for: the last ten (the number without a country or trunk prefix), or all if fewer; none below seven.</summary>
    private static string? PhoneCore(string? phone)
    {
        string digits = Digits(phone ?? string.Empty);
        return digits.Length < 7 ? null : digits.Length > 10 ? digits[^10..] : digits.TrimStart('0') is { Length: >= 7 } trimmed ? trimmed : digits;
    }

    // ---- The recorded name ----------------------------------------------------------------------------------------

    /// <summary>The recorded name and each part of two or more letters as whole words, folded; the longest first.</summary>
    private static Regex? NamePattern(string fullName)
    {
        string folded = Fold(fullName ?? string.Empty).Text;
        string[] parts = [.. folded
            .Split([' ', '\t', '\n', '-', '\'', '’', '.', ','], StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Count(char.IsLetter) >= 2)
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(p => p.Length)
            .ThenBy(p => p, StringComparer.Ordinal)];
        return parts.Length == 0
            ? null
            : new Regex(@"(?<![\p{L}\p{N}])(?:" + string.Join('|', parts.Select(Regex.Escape)) + @")(?![\p{L}\p{N}])", Options);
    }

    /// <summary>Replaces every match of <paramref name="pattern"/> on the folded form of <paramref name="text"/> in the original text.</summary>
    private static string ReplaceFolded(string text, Regex pattern, string marker)
    {
        (string folded, int[] origin) = Fold(text);
        MatchCollection matches = pattern.Matches(folded);
        if (matches.Count == 0)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        int copied = 0;
        foreach (Match match in matches)
        {
            int start = origin[match.Index];
            int end = origin[match.Index + match.Length - 1] + 1;
            while (end < text.Length && CharUnicodeInfo.GetUnicodeCategory(text[end]) == UnicodeCategory.NonSpacingMark)
            {
                end++;
            }

            if (start < copied)
            {
                continue;
            }

            result.Append(text, copied, start - copied).Append(marker);
            copied = end;
        }

        return result.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>
    /// The comparison form (spec 0015, Clarify): Turkish <c>İ</c>, <c>I</c> and <c>ı</c> become <c>i</c>, everything is lower
    /// case, and diacritics are dropped (<c>Ş</c> = <c>S</c>, <c>Ğ</c> = <c>G</c>). <c>origin[i]</c> is the index in the
    /// original text of the folded character <c>i</c>; a combining mark folds to nothing.
    /// </summary>
    internal static (string Text, int[] Origin) Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        var origin = new List<int>(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is 'İ' or 'I' or 'ı')
            {
                folded.Append('i');
                origin.Add(i);
                continue;
            }

            if (char.IsSurrogate(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                if (char.IsSurrogate(c))
                {
                    folded.Append(c);
                    origin.Add(i);
                }

                continue;
            }

            string decomposed = char.ToLowerInvariant(c).ToString().Normalize(NormalizationForm.FormD);
            foreach (char d in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(d) != UnicodeCategory.NonSpacingMark)
                {
                    folded.Append(d == 'ı' ? 'i' : d);
                    origin.Add(i);
                }
            }
        }

        return (folded.ToString(), [.. origin]);
    }

    private static string Alternation(IEnumerable<string> labels) =>
        string.Join('|', labels.Distinct(StringComparer.Ordinal).OrderByDescending(l => l.Length).Select(l => Regex.Escape(l).Replace(@"\ ", @"\s+", StringComparison.Ordinal)));
}
