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
/// its kind:
/// <list type="bullet">
/// <item>whole lines: a line with a personal detail (labelled with or without a separator, a label alone on its line and
/// the value on the next, a table row holding one, a plain statement of family status), every line under a
/// personal-details, contact or references heading, a full date standing alone in the CV's header, and an address line;</item>
/// <item>inside a line: e-mail addresses, links, <c>@handles</c> and handles after a platform's name, name-bearing
/// domains, phone numbers (also split across a line break, and the recorded phone in any spelling), Turkish national
/// ids (checksum) and United Kingdom National Insurance numbers, and the recorded name — each part of two or more
/// letters, the parts written together, letter-spaced, a middle initial between them, a maiden name after
/// <c>née</c> — as whole words, ignoring case, Turkish and Latin diacritics and compatibility forms.</item>
/// </list>
/// Everything else stays as written (BR-12c). Over-redaction is accepted, under-redaction is not; identity in free prose
/// stays a known residual risk (backlog B-3; <c>docs/security.md</c>, File uploads).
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

    /// <summary>The CV header (before the first section heading) is at most this many non-empty lines.</summary>
    private const int HeaderLines = 15;

    /// <summary>A personal-details, contact or references block (after its heading) is at most this many non-empty lines.</summary>
    private const int BlockLines = 12;

    /// <summary>A label followed by its value without a separator counts on a line or table cell of at most this many words.</summary>
    private const int ShortLineWords = 4;

    private const RegexOptions Options = RegexOptions.CultureInvariant;

    /// <summary>The masked text of every section, in order, each keeping its number (its page, BR-02).</summary>
    public static IReadOnlyList<CvSection> Redact(IReadOnlyList<CvSection> sections, CvIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(identity);
        var context = Context.Of(identity);
        var blocks = new Blocks();
        return [.. sections.Select(s => new CvSection(s.Number, RedactText(s.Text, context, blocks)))];
    }

    /// <summary>The masked form of one text, line by line.</summary>
    public static string RedactText(string text, CvIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return RedactText(text, Context.Of(identity), new Blocks());
    }

    private static string RedactText(string text, Context context, Blocks blocks)
    {
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        JoinSplitPhones(lines, context);
        bool[] whole = WholeLines(lines, blocks);
        for (int i = 0; i < lines.Length; i++)
        {
            string indent = lines[i][..(lines[i].Length - lines[i].TrimStart().Length)];
            lines[i] = whole[i] ? indent + PersonalDetailMarker : RedactLine(lines[i], context);
        }

        return string.Join('\n', lines);
    }

    private static string RedactLine(string line, Context context)
    {
        if (line.Length == 0)
        {
            return line;
        }

        if (IsAddressLine(line, Fold(line).Text))
        {
            return line[..(line.Length - line.TrimStart().Length)] + AddressMarker;
        }

        string masked = line;
        if (!string.IsNullOrWhiteSpace(context.Identity.Email))
        {
            masked = masked.Replace(context.Identity.Email.Trim(), EmailMarker, StringComparison.OrdinalIgnoreCase);
        }

        masked = EmailPattern().Replace(masked, EmailMarker);
        masked = PlatformHandlePattern().Replace(masked, PlatformHandle);
        masked = SchemeLinkPattern().Replace(masked, LinkMarker);
        masked = WwwLinkPattern().Replace(masked, LinkMarker);
        masked = KnownSiteLinkPattern().Replace(masked, LinkMarker);
        masked = PathLinkPattern().Replace(masked, LinkMarker);
        masked = BareDomainPattern().Replace(masked, LinkMarker);
        masked = DomainPattern().Replace(masked, m => context.HoldsNamePart(m.Value) ? LinkMarker : m.Value);
        masked = HandlePattern().Replace(masked, LinkMarker);
        masked = NationalIdPattern().Replace(masked, m => IsTurkishNationalId(m.Value) ? PersonalDetailMarker : m.Value);
        masked = InsuranceNumberPattern().Replace(masked, PersonalDetailMarker);
        masked = MaskPhones(masked, context);
        return MaskName(masked, context);
    }

    // ---- Whole lines -----------------------------------------------------------------------------------------------

    /// <summary>
    /// Labels of a personal detail, folded (lower case, no diacritics, Turkish i). A label counts followed by a separator
    /// (<c>:</c>, a tab, <c>|</c>, a dash), alone on its line or table cell (its value is the next), or followed by its value
    /// on a line or cell of at most <see cref="ShortLineWords"/> words; a specific label of several words also followed
    /// by a space on any line.
    /// </summary>
    private static readonly string[] Labels =
    [
        "dogum tarihi", "dogum yeri", "dogum yili", "dogum", "d. tarihi", "d.tarihi", "dog. tarihi", "dog.tarihi", "yas", "yasi",
        "cinsiyet", "cinsiyeti", "medeni hal", "medeni hali", "medeni durum", "medeni durumu", "uyruk", "uyrugu", "uyrugum",
        "milliyet", "vatandaslik", "askerlik", "askerlik durumu", "askerlik hizmeti", "ehliyet", "ehliyet sinifi",
        "surucu belgesi", "din", "dini", "saglik", "saglik durumu", "engel durumu", "engellilik", "engellilik durumu",
        "engelli", "fotograf", "foto", "kan grubu", "kimlik no", "kimlik numarasi", "tc kimlik no", "tc kimlik numarasi",
        "tc kimlik", "t.c. kimlik no", "t.c. kimlik numarasi", "t.c. kimlik", "tckn", "nufus", "baba adi", "anne adi",
        "sigara", "sigara kullanimi",
        "date of birth", "birth date", "birthdate", "birthday", "dob", "d.o.b.", "d.o.b", "born", "born in", "place of birth",
        "birthplace", "age", "gender", "sex", "pronouns", "marital status", "nationality", "citizenship", "visa status",
        "visa", "work permit", "military service", "military status", "military", "driving licence", "driving license",
        "driver's license", "driver's licence", "drivers license", "drivers licence", "religion", "health", "health status",
        "disability", "photo", "photograph", "blood type", "blood group", "national id", "id number",
        "national insurance", "national insurance number", "ni number", "father's name", "mother's name", "father’s name",
        "mother’s name", "fathers name", "mothers name", "smoking", "smoker",
    ];

    private static readonly string[] SpacedLabels =
    [
        "dogum tarihi", "dogum yeri", "d. tarihi", "dog. tarihi", "medeni hal", "medeni hali", "medeni durumu",
        "askerlik durumu", "askerlik hizmeti", "ehliyet sinifi", "surucu belgesi", "saglik durumu", "kan grubu",
        "kimlik numarasi", "tc kimlik no", "t.c. kimlik no", "baba adi", "anne adi", "sigara kullanimi",
        "date of birth", "place of birth", "born in", "marital status", "visa status", "military service", "military status",
        "driving licence", "driving license", "driver's license", "driver's licence", "blood type", "blood group",
        "father's name", "mother's name", "father’s name", "mother’s name", "national insurance",
    ];

    private const string Bullets = @"[\s\-–—•*·▪●►]*";

    private static readonly Regex PersonalDetailAtStart = new(
        "^" + Bullets + "(?:" + Alternation(Labels) + @")\s*(?:[:：|\t]|-\s|–|—)"
        + "|^" + Bullets + "(?:" + Alternation(SpacedLabels) + @")\s+\S",
        Options);

    private static readonly Regex LabelThenValue = new("^" + Bullets + "(?:" + Alternation(Labels) + @")\s+\S", Options);

    private static readonly Regex PersonalDetailInside = new(
        @"(?<![\p{L}\p{N}])(?:" + Alternation(Labels) + @")\s*[:：]",
        Options);

    /// <summary>Plain statements of family or birth status (folded). Free prose beyond these stays a residual risk.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:dogumluyum|dogumlu|evliyim|bekarim|bosandim|annesiyim|babasiyim|cocuk annesi|cocuk babasi|cocuk annesiyim|cocuk babasiyim|hamileyim|dogum izni|mother of|father of|married with|maternity leave|paternity leave|parental leave|pregnant)(?![\p{L}\p{N}])", Options)]
    private static partial Regex StatementPattern();

    /// <summary>A table row or a line of several details: cells and segments split at a tab, <c>|</c>, <c>·</c> or a bullet.</summary>
    [GeneratedRegex(@"[\t|·•▪●]", Options)]
    private static partial Regex SegmentSeparator();

    /// <summary>Section headings, folded and bare (no bullet, no colon): the CV header ends at the first.</summary>
    private static readonly HashSet<string> SectionHeadings = new(StringComparer.Ordinal)
    {
        "deneyim", "deneyimler", "is deneyimi", "is deneyimleri", "mesleki deneyim", "tecrube", "tecrubeler", "is tecrubesi",
        "egitim", "egitim bilgileri", "egitim durumu", "ogrenim", "yetenekler", "beceriler", "yetkinlikler",
        "teknik yetkinlikler", "teknik beceriler", "diller", "yabanci dil", "yabanci diller", "sertifikalar", "kurslar",
        "sertifikalar ve kurslar", "projeler", "hakkimda", "ozet", "profil", "kariyer hedefi", "hobiler", "ilgi alanlari",
        "oduller", "gonullu calismalar",
        "experience", "work experience", "professional experience", "employment", "employment history", "work history",
        "career history", "education", "skills", "technical skills", "core skills", "languages", "certifications",
        "certificates", "courses", "projects", "summary", "profile", "professional summary", "about me", "objective",
        "career objective", "interests", "hobbies", "awards", "volunteering",
    };

    /// <summary>Headings whose whole block is personal data: personal details, contact, references (third parties).</summary>
    private static readonly HashSet<string> PersonalHeadings = new(StringComparer.Ordinal)
    {
        "kisisel bilgiler", "kisisel bilgi", "kisisel", "kisisel detaylar", "kisisel veriler", "iletisim", "iletisim bilgileri",
        "referanslar", "referans", "referanslarim",
        "personal information", "personal details", "personal data", "personal info", "personal", "contact",
        "contact information", "contact details", "references", "referees",
    };

    /// <summary>Where the reading is, across the sections of one CV: in the header, in a personal block.</summary>
    private sealed class Blocks
    {
        public int HeaderLeft { get; set; } = HeaderLines;

        public int PersonalLeft { get; set; }
    }

    /// <summary>The lines replaced whole by the personal-detail marker.</summary>
    private static bool[] WholeLines(string[] lines, Blocks blocks)
    {
        bool[] whole = new bool[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            string folded = Fold(lines[i]).Text;
            string bare = Bare(folded);
            if (bare.Length == 0)
            {
                continue;
            }

            if (SectionHeadings.Contains(bare) || PersonalHeadings.Contains(bare))
            {
                blocks.HeaderLeft = 0;
                blocks.PersonalLeft = PersonalHeadings.Contains(bare) ? BlockLines : 0;
                continue;
            }

            if (blocks.PersonalLeft > 0)
            {
                blocks.PersonalLeft--;
                whole[i] = true;
                continue;
            }

            if (blocks.HeaderLeft > 0)
            {
                blocks.HeaderLeft--;
                whole[i] |= HasStandaloneFullDate(folded);
            }

            if (Labels.Contains(bare, StringComparer.Ordinal))
            {
                // A label alone on its line (a sidebar, a table read column by column): its value is the next line.
                whole[i] = true;
                int next = Array.FindIndex(lines, i + 1, l => l.Trim().Length > 0);
                if (next > 0 && Bare(Fold(lines[next]).Text) is var value && !SectionHeadings.Contains(value) && !PersonalHeadings.Contains(value))
                {
                    whole[next] = true;
                }
            }

            whole[i] |= IsPersonalDetailLine(folded);
        }

        return whole;
    }

    private static bool IsPersonalDetailLine(string folded)
    {
        if (PersonalDetailInside.IsMatch(folded) || StatementPattern().IsMatch(folded))
        {
            return true;
        }

        string[] segments = [.. SegmentSeparator().Split(folded).Select(s => s.Trim()).Where(s => s.Length > 0)];
        for (int s = 0; s < segments.Length; s++)
        {
            string segment = segments[s];
            if (PersonalDetailAtStart.IsMatch(segment)
                || TcNumberPattern().IsMatch(segment)
                || (LabelThenValue.IsMatch(segment) && WordCount(segment) <= ShortLineWords)
                || (s + 1 < segments.Length && Labels.Contains(Bare(segment), StringComparer.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><c>TC 10000000146</c>, <c>T.C.: …</c>: the short form counts before a number only (<c>T.C. Ziraat Bankası</c> is an employer).</summary>
    [GeneratedRegex(@"^[\s\-–—•*·▪●►]*t\.?\s?c\.?\s*[:：|\t]?\s*\d", Options)]
    private static partial Regex TcNumberPattern();

    private static int WordCount(string text) => text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));

    /// <summary>The folded line without leading bullets, a trailing colon and surrounding white space.</summary>
    private static string Bare(string folded) => BareTrim().Replace(folded, string.Empty);

    [GeneratedRegex(@"^[\s\-–—•*·▪●►]+|[\s:：]+$", Options)]
    private static partial Regex BareTrim();

    /// <summary>
    /// A full date (day, month and year) that is not part of a range: in the CV header it is a birth date (decision of fix
    /// round 1: employment dates are ranges or month and year, and come after the first section heading).
    /// </summary>
    private static bool HasStandaloneFullDate(string folded)
    {
        foreach (Match date in FullDatePattern().Matches(folded))
        {
            string before = folded[..date.Index].TrimEnd();
            string after = folded[(date.Index + date.Length)..].TrimStart();
            bool range = (before.Length > 0 && before[^1] is '-' or '–' or '—') || (after.Length > 0 && after[0] is '-' or '–' or '—');
            if (!range)
            {
                return true;
            }
        }

        return false;
    }

    private const string Months = "ocak|subat|mart|nisan|mayis|haziran|temmuz|agustos|eylul|ekim|kasim|aralik|january|february|march|april|may|june|july|august|september|october|november|december|sept|jan|feb|mar|apr|jun|jul|aug|sep|oct|nov|dec";

    [GeneratedRegex(@"(?<![\p{N}])(?:\d{1,2}[./\-]\d{1,2}[./\-](?:19|20)\d{2}|(?:19|20)\d{2}[-/.]\d{1,2}[-/.]\d{1,2}|\d{1,2}\.?\s+(?:" + Months + @")\.?,?\s+(?:19|20)\d{2}|(?:" + Months + @")\.?\s+\d{1,2},?\s+(?:19|20)\d{2})(?![\p{N}])", Options)]
    private static partial Regex FullDatePattern();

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

    /// <summary>
    /// A handle after a platform's name, with or without <c>@</c>: after a separator (<c>Instagram: aysenur.y</c>,
    /// <c>Skype: live:x</c>), or after a space when it looks like a handle (<c>skype olly_b</c>: a digit, <c>_</c>,
    /// <c>.</c>, <c>:</c> or <c>@</c>), so <c>GitHub Actions</c> stays.
    /// </summary>
    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}])(?<label>instagram|insta|skype|twitter\s*/\s*x|x\s*/\s*twitter|twitter|github|gitlab|bitbucket|linkedin|telegram|tiktok|facebook|medium|behance|dribbble|stackoverflow|kaggle|discord|mastodon|threads|youtube)(?<sep>\s*[:：|]\s*|\s+[-–]\s+|\s+)(?<handle>@?[\p{L}\p{N}_.:\-/]*[\p{L}\p{N}_])", Options)]
    private static partial Regex PlatformHandlePattern();

    private static string PlatformHandle(Match match)
    {
        string handle = match.Groups["handle"].Value;
        bool separated = match.Groups["sep"].Value.Trim().Length > 0;
        bool looksLikeHandle = handle.Any(c => char.IsAsciiDigit(c) || c is '_' or '.' or ':' or '@');
        return separated || looksLikeHandle
            ? match.Groups["label"].Value + match.Groups["sep"].Value + LinkMarker
            : match.Value;
    }

    [GeneratedRegex(@"(?i)\b(?:https?|ftp)://[^\s<>()\[\]""]+[^\s<>()\[\]"".,;:!?]", Options)]
    private static partial Regex SchemeLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/])www\.[^\s<>()\[\]""]+[^\s<>()\[\]"".,;:!?]", Options)]
    private static partial Regex WwwLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)?(?:linkedin|github|gitlab|bitbucket|behance|dribbble|medium|twitter|x|instagram|facebook|stackoverflow|kaggle|youtube|t)\.(?:com|me|io|co)(?:/[^\s<>()\[\]""]*[^\s<>()\[\]"".,;:!?])?(?![\p{L}\p{N}])", Options)]
    private static partial Regex KnownSiteLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)+(?:com|net|org|io|dev|me|co|tr|info|biz|app|ai|edu|gov|uk|de|eu|page|site|xyz)(?:\.[a-z]{2})?/[^\s<>()\[\]""]*[^\s<>()\[\]"".,;:!?]?", Options)]
    private static partial Regex PathLinkPattern();

    /// <summary>
    /// A bare domain in lower case (<c>ayse.dev</c>, <c>northwind.co.uk</c>, <c>ornek.com.tr</c>); a skill written in
    /// capitals (<c>ASP.NET</c>) is not a link.
    /// </summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)+(?:(?:com|net|org|io|dev|me|info|app|page|site|xyz)(?:\.tr)?|(?:co|com|org|net|ac|gov|ltd|plc|gen|web|bel|biz|edu|k12)\.(?:uk|tr|au|nz|za|in|jp|kr|br))(?![\p{L}\p{N}/@])", Options)]
    private static partial Regex BareDomainPattern();

    /// <summary>A word with dots in any case (<c>Brennan-Hartley.co.uk</c>): a link when it holds a part of the recorded name.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}.@/\-\[])[\p{L}\p{N}\-]+(?:\.[\p{L}\p{N}\-]+)*\.\p{L}{2,6}(?![\p{L}\p{N}@])", Options)]
    private static partial Regex DomainPattern();

    [GeneratedRegex(@"(?<![\p{L}\p{N}._%+\-@/\[])@[A-Za-z0-9_](?:[A-Za-z0-9_.]*[A-Za-z0-9_])?", Options)]
    private static partial Regex HandlePattern();

    // ---- National ids ----------------------------------------------------------------------------------------------

    /// <summary>Eleven digits standing alone, the first not 0: a Turkish national id when its checksum holds.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])[1-9]\d{10}(?![\p{L}\p{N}])", Options)]
    private static partial Regex NationalIdPattern();

    /// <summary>The Turkish national id's check digits: the tenth from the odd and even places, the eleventh from the first ten.</summary>
    private static bool IsTurkishNationalId(string digits)
    {
        int[] d = [.. digits.Select(c => c - '0')];
        int odd = d[0] + d[2] + d[4] + d[6] + d[8];
        int even = d[1] + d[3] + d[5] + d[7];
        int tenth = ((((odd * 7) - even) % 10) + 10) % 10;
        return d[9] == tenth && d[10] == d[..10].Sum() % 10;
    }

    /// <summary>A United Kingdom National Insurance number: two letters, three pairs of digits, a letter A–D (<c>QQ 12 34 56 C</c>).</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])[A-Z]{2}\s?\d{2}\s?\d{2}\s?\d{2}\s?[A-D](?![\p{L}\p{N}])", Options)]
    private static partial Regex InsuranceNumberPattern();

    // ---- Phone numbers (at least 7 digits) ------------------------------------------------------------------------

    private static string MaskPhones(string text, Context context)
    {
        string masked = text;
        if (context.PhoneDigits is { } phoneDigits)
        {
            masked = DigitRunPattern().Replace(masked, m => Digits(m.Value).Contains(phoneDigits, StringComparison.Ordinal) ? PhoneMarker : m.Value);
        }

        masked = InternationalPhonePattern().Replace(masked, m => DigitCount(m.Value) >= 7 ? PhoneMarker : m.Value);
        masked = TurkishPhonePattern().Replace(masked, PhoneMarker);
        masked = TurkishMobilePattern().Replace(masked, PhoneMarker);
        masked = GroupedPhonePattern().Replace(masked, PhoneMarker);
        return UkLandlinePattern().Replace(masked, m => DigitCount(m.Value) is >= 10 and <= 11 ? PhoneMarker : m.Value);
    }

    private static bool IsWholePhone(string text, Context context) =>
        MaskPhones(text.Trim(), context) == PhoneMarker;

    /// <summary>
    /// A phone number a PDF wrapped onto the next line (<c>0 532 987 65</c> / <c>43</c>): when the digits ending one line
    /// and those starting the next make one phone number, and the first part alone does not, both parts are masked.
    /// </summary>
    private static void JoinSplitPhones(string[] lines, Context context)
    {
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            Match tail = PhoneTailPattern().Match(lines[i]);
            Match head = PhoneHeadPattern().Match(lines[i + 1]);
            if (!tail.Success || !head.Success || DigitCount(tail.Value) < 5 || IsWholePhone(tail.Value, context))
            {
                continue;
            }

            if (IsWholePhone(tail.Value.Trim() + " " + head.Value.Trim(), context))
            {
                lines[i] = lines[i][..tail.Index] + (tail.Value.StartsWith(' ') ? " " : string.Empty) + PhoneMarker;
                lines[i + 1] = lines[i + 1][..head.Index] + PhoneMarker + lines[i + 1][(head.Index + head.Length)..];
            }
        }
    }

    [GeneratedRegex(@"(?<![\p{L}\p{N}])\s?\+?\(?\d[\d\s().\-]*\d\s*$", Options)]
    private static partial Regex PhoneTailPattern();

    [GeneratedRegex(@"(?<=^\s*)\d[\d\s().\-]*?(?=\s*(?:$|[^\d\s().\-]))", Options)]
    private static partial Regex PhoneHeadPattern();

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

    /// <summary>A United Kingdom number with its trunk 0: <c>(020) 7946 1234</c>, <c>01632 960123</c>, <c>07700 900123</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])\(?0\d{2,4}\)?[\s.\-]?\d{3,4}[\s.\-]?\d{3,4}(?![\p{L}\p{N}])", Options)]
    private static partial Regex UkLandlinePattern();

    private static string Digits(string value) => new([.. value.Where(char.IsAsciiDigit)]);

    private static int DigitCount(string value) => value.Count(char.IsAsciiDigit);

    /// <summary>The recorded phone's digits to look for: the last ten (the number without a country or trunk prefix), or all if fewer; none below seven.</summary>
    private static string? PhoneCore(string? phone)
    {
        string digits = Digits(phone ?? string.Empty);
        return digits.Length < 7 ? null : digits.Length > 10 ? digits[^10..] : digits.TrimStart('0') is { Length: >= 7 } trimmed ? trimmed : digits;
    }

    // ---- The recorded name ----------------------------------------------------------------------------------------

    /// <summary>What the rules look for of one candidate, prepared once per CV.</summary>
    private sealed class Context
    {
        private Context(CvIdentity identity, string[] nameParts, string[] nameForms)
        {
            Identity = identity;
            NameParts = nameParts;
            NameForms = new HashSet<string>(nameForms, StringComparer.Ordinal);
            PhoneDigits = PhoneCore(identity.Phone);
            Name = nameForms.Length == 0
                ? null
                : new Regex(@"(?<![\p{L}\p{N}])(?:" + string.Join('|', nameForms.Select(Regex.Escape)) + @")(?![\p{L}\p{N}])", Options);
        }

        public CvIdentity Identity { get; }

        /// <summary>Folded parts of the recorded name of two or more letters.</summary>
        public string[] NameParts { get; }

        /// <summary>The parts and the parts written together (<c>aysenur</c>, <c>nuryilmaz</c>, <c>aysenuryilmaz</c>).</summary>
        public HashSet<string> NameForms { get; }

        public Regex? Name { get; }

        public string? PhoneDigits { get; }

        public static Context Of(CvIdentity identity)
        {
            string folded = Fold(identity.FullName ?? string.Empty).Text;
            string[] parts = [.. folded
                .Split([' ', '\t', '\n', '-', '\'', '’', '.', ','], StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p.Count(char.IsLetter) >= 2)];
            var forms = new List<string>(parts);
            for (int start = 0; start < parts.Length; start++)
            {
                for (int end = start + 1; end < parts.Length; end++)
                {
                    forms.Add(string.Concat(parts[start..(end + 1)]));
                }
            }

            string[] ordered = [.. forms.Distinct(StringComparer.Ordinal).OrderByDescending(p => p.Length).ThenBy(p => p, StringComparer.Ordinal)];
            return new Context(identity, [.. parts.Distinct(StringComparer.Ordinal)], ordered);
        }

        /// <summary>Whether a domain-like word holds a name part of three or more letters (<c>brennan-hartley.co.uk</c>).</summary>
        public bool HoldsNamePart(string word)
        {
            string folded = Fold(word).Text;
            return NameParts.Any(p => p.Length >= 3 && folded.Contains(p, StringComparison.Ordinal));
        }
    }

    private static string MaskName(string text, Context context)
    {
        string masked = text;
        if (context.Name is { } name)
        {
            masked = ReplaceFolded(masked, name, _ => NameMarker);
        }

        // Letter-spaced: "A Y Ş E  Y I L M A Z" — single letters one space apart make a word.
        masked = ReplaceFolded(masked, LetterSpacedPattern(), m => context.NameForms.Contains(m.Value.Replace(" ", string.Empty, StringComparison.Ordinal)) ? NameMarker : null);

        // A maiden name after "née", "kızlık soyadı" or "maiden name": the next word.
        masked = ReplaceFolded(masked, MaidenNamePattern(), _ => NameMarker, group: "name");

        // A middle initial between two parts of the recorded name: "Oliver J. Brennan-Hartley".
        return MiddleInitialPattern().Replace(masked, NameMarker);
    }

    [GeneratedRegex(@"(?<![\p{L}\p{N}])\p{L}(?: \p{L}){2,}(?![\p{L}\p{N}])", Options)]
    private static partial Regex LetterSpacedPattern();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:nee|kizlik soyadi|maiden name)\s*[:：]?\s*(?<name>\p{L}+)", Options)]
    private static partial Regex MaidenNamePattern();

    [GeneratedRegex(@"(?<=\[name\][ \t]{1,3})\p{Lu}\.?(?=[ \t]{1,3}\[name\])", Options)]
    private static partial Regex MiddleInitialPattern();

    /// <summary>
    /// Replaces every match of <paramref name="pattern"/> (or of its <paramref name="group"/>) on the folded form of
    /// <paramref name="text"/> in the original text by what <paramref name="replacement"/> answers; <c>null</c> keeps it.
    /// </summary>
    private static string ReplaceFolded(string text, Regex pattern, Func<Group, string?> replacement, string? group = null)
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
            Group target = group is null ? match : match.Groups[group];
            if (!target.Success || target.Length == 0 || replacement(target) is not { } marker)
            {
                continue;
            }

            int start = origin[target.Index];
            int end = origin[target.Index + target.Length - 1] + 1;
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
    /// The comparison form (spec 0015, Clarify; fix round 1, L-1): compatibility forms unfolded (<c>NormalizationForm.FormKD</c>:
    /// ligatures such as <c>ﬁ</c>, full-width letters), Turkish <c>İ</c>, <c>I</c> and <c>ı</c> become <c>i</c>, everything
    /// is lower case, and diacritics are dropped (<c>Ş</c> = <c>S</c>, <c>Ğ</c> = <c>G</c>). <c>origin[i]</c> is the index
    /// in the original text of the folded character <c>i</c>; a combining mark folds to nothing, a ligature to several.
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

            string decomposed = char.ToLowerInvariant(c).ToString().Normalize(NormalizationForm.FormKD);
            foreach (char d in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(d) != UnicodeCategory.NonSpacingMark)
                {
                    char lower = char.ToLowerInvariant(d);
                    folded.Append(lower is 'ı' or 'İ' ? 'i' : lower);
                    origin.Add(i);
                }
            }
        }

        return (folded.ToString(), [.. origin]);
    }

    private static string Alternation(IEnumerable<string> labels) =>
        string.Join('|', labels.Distinct(StringComparer.Ordinal).OrderByDescending(l => l.Length).Select(l => Regex.Escape(l).Replace(@"\ ", @"\s+", StringComparison.Ordinal)));
}
