using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;

namespace AnewHr.Application.Features.CandidateCvs;

/// <summary>The candidate's own recorded data the masking looks for (spec 0015, Clarify, The masked evidence text).</summary>
public sealed record CvIdentity(string FullName, string? Email, string? Phone)
{
    /// <summary>Personal data: never in a log line (AC-9).</summary>
    public override string ToString() => nameof(CvIdentity);
}

/// <summary>
/// Makes the masked evidence text of a CV (spec 0015, Requirement 4; S2, S7): deterministic redaction, no engine and no
/// guessing, so the same text and the same candidate data always give the same result. The masked text is the product's
/// evidence, so a rule masks only text shaped like a personal detail (fix round 2: precision counts as much as recall).
/// Replaced, each by the marker of its kind:
/// <list type="bullet">
/// <item>whole lines: a line with a personal detail (a label followed by a separator, or by a value-shaped tail when the
/// label is also an ordinary word such as <i>Health</i> or <i>Sağlık</i>), labels alone on their lines and as many value
/// lines after them (a sidebar, a label column beside a value column, a label at the bottom of a page), every line under a
/// personal-details, contact or references heading until the next listed heading (also inflected: one Turkish possessive
/// or plural, or English plural, suffix of the last word, fix round 6) or a line made only of heading words (never a
/// guess that a line looks like a heading: fix round 4, R-06; a line saying references are given on request stays) — a
/// personal-details or contact block at most 12 lines, a references block to the end of the text (fix round 5) unless
/// its heading is a job's label (fix round 6), which ends at the next work-date range or after 5 lines (fix round 7), and
/// a references label with its value on the line keeps the label only (fix round 7) — a full date standing alone in the
/// CV's header, and an address (a labelled address, a street word with its name and number, a postcode beside a
/// city);</item>
/// <item>sentences: a plain statement of family or birth status;</item>
/// <item>inside a line: e-mail addresses, links, <c>@handles</c> and handles after a platform's name (also on the next
/// line after a wrap), name-bearing domains, phone numbers (also split across a line break), Turkish national ids
/// (checksum) and United Kingdom National Insurance numbers, pronoun sets, and the recorded name — each part of two or
/// more letters, the parts written together, letter-spaced (also across a wrap), a middle initial between them, a maiden
/// name after <c>née</c> — as whole words, ignoring case, Turkish and Latin diacritics and compatibility forms.</item>
/// </list>
/// Everything else stays as written (BR-12c). Every pattern runs in linear time and under a match timeout, and the
/// caller's time limit is checked line by line: past either the file is refused as too slow (review M-3). Identity in
/// free prose stays a known residual risk (backlog B-3; <c>docs/security.md</c>, File uploads).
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

    /// <summary>A single match of any pattern taking longer than this refuses the file as too slow (review M-3).</summary>
    private const int MatchTimeoutMilliseconds = 1000;

    /// <summary>The CV header (before the first section heading) is at most this many non-empty lines.</summary>
    private const int HeaderLines = 15;

    /// <summary>
    /// A personal-details or contact block (after its heading) is at most this many non-empty lines; its values carry their
    /// own labels or shapes, masked past the cap by those rules. A references block has no cap (fix round 5, review round 5
    /// L-2, VERIFY R4-F1: a fourth referee, or the tail of a third of five lines, was kept after the 12th line): a referee's
    /// name has no shape a rule could find, so the block runs to the next listed heading, a line made only of heading
    /// words, or the end of the text.
    /// </summary>
    private const int BlockLines = 12;

    /// <summary>
    /// A job's references label (<see cref="IsJobReferenceLabel"/>) masks at most this many lines: a referee's name, title,
    /// company, phone and e-mail. Its block ends earlier at a line holding a work-date range (the next job) or a listed
    /// heading (fix round 7, R-06, VERIFY R5-F2: the 12-line cap was a line count, not a structural end, and took the
    /// next two jobs).
    /// </summary>
    private const int JobLabelLines = 5;

    /// <summary>Headings whose block is third parties' data (folded keys of <see cref="PersonalHeadings"/>): uncapped.</summary>
    internal static readonly HashSet<string> ReferencesHeadings = new(StringComparer.Ordinal)
    {
        "referanslar", "referans", "referanslarim", "references", "referees", "reference", "referee",
    };

    /// <summary>A label followed by its value without a separator counts on a line or table cell of at most this many words.</summary>
    private const int ShortLineWords = 4;

    /// <summary>The most value lines a run of labels alone on their lines waits for.</summary>
    private const int MaxPendingValues = 12;

    /// <summary>A name part written letter by letter is at most this many letters (bounds the search across a wrap).</summary>
    private const int MaxSpacedLetters = 40;

    private const RegexOptions Options = RegexOptions.CultureInvariant;

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(MatchTimeoutMilliseconds);

    /// <summary>
    /// The masked text of every section, in order, each keeping its number (its page, BR-02). <paramref name="deadline"/>
    /// is called line by line and throws when the caller's time limit has passed.
    /// </summary>
    public static IReadOnlyList<CvSection> Redact(IReadOnlyList<CvSection> sections, CvIdentity identity, Action? deadline = null)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(identity);
        try
        {
            var context = Context.Of(identity);
            var blocks = new Blocks();
            return [.. sections.Select(s => new CvSection(s.Number, RedactText(s.Text, context, blocks, deadline)))];
        }
        catch (RegexMatchTimeoutException)
        {
            throw new FileRefusedException(FileRefusedException.TooSlow);
        }
    }

    /// <summary>The masked form of one text, line by line.</summary>
    public static string RedactText(string text, CvIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        try
        {
            return RedactText(text, Context.Of(identity), new Blocks(), deadline: null);
        }
        catch (RegexMatchTimeoutException)
        {
            throw new FileRefusedException(FileRefusedException.TooSlow);
        }
    }

    private static string RedactText(string text, Context context, Blocks blocks, Action? deadline)
    {
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        JoinSplitPhones(lines, context);
        JoinWrappedHandles(lines);
        JoinWrappedLetterSpacedNames(lines, context);
        string?[] labelOnly = new string?[lines.Length];
        bool[] whole = WholeLines(lines, blocks, deadline, labelOnly);
        for (int i = 0; i < lines.Length; i++)
        {
            deadline?.Invoke();
            string indent = lines[i][..(lines[i].Length - lines[i].TrimStart().Length)];
            lines[i] = whole[i] ? indent + PersonalDetailMarker
                : labelOnly[i] is { } label ? label + " " + PersonalDetailMarker
                : RedactLine(lines[i], context);
        }

        return string.Join('\n', lines);
    }

    private static string RedactLine(string line, Context context)
    {
        if (line.Length == 0)
        {
            return line;
        }

        if (IsAddressLine(line))
        {
            return line[..(line.Length - line.TrimStart().Length)] + AddressMarker;
        }

        string masked = MaskStatements(line);
        if (!string.IsNullOrWhiteSpace(context.Identity.Email))
        {
            masked = masked.Replace(context.Identity.Email.Trim(), EmailMarker, StringComparison.OrdinalIgnoreCase);
        }

        masked = EmailPattern().Replace(masked, EmailMarker);
        string before = masked;
        masked = PlatformHandlePattern().Replace(masked, m => PlatformHandle(m, before));
        masked = SchemeLinkPattern().Replace(masked, LinkMarker);
        masked = WwwLinkPattern().Replace(masked, LinkMarker);
        masked = KnownSiteLinkPattern().Replace(masked, LinkMarker);
        masked = PathLinkPattern().Replace(masked, LinkMarker);
        masked = BareDomainPattern().Replace(masked, LinkMarker);
        masked = DomainPattern().Replace(masked, m => context.HoldsNamePart(m.Value) ? LinkMarker : m.Value);
        masked = HandlePattern().Replace(masked, LinkMarker);
        masked = NationalIdPattern().Replace(masked, m => IsTurkishNationalId(m.Value) ? PersonalDetailMarker : m.Value);
        masked = InsuranceNumberPattern().Replace(masked, PersonalDetailMarker);
        masked = ReplaceFolded(masked, PronounPattern(), _ => PersonalDetailMarker);
        masked = MaskPhones(masked, context);
        return MaskName(masked, context);
    }

    // ---- Whole lines -----------------------------------------------------------------------------------------------

    /// <summary>
    /// Labels of a personal detail, folded (lower case, no diacritics, Turkish i). A label counts followed by a separator
    /// (<c>:</c>, a tab, <c>|</c>, a dash), alone on its line or table cell (its value is the next), or followed by its value
    /// on a line or cell of at most <see cref="ShortLineWords"/> words; a specific label of several words also followed
    /// by a space on any line. An <see cref="AmbiguousLabels">ambiguous</see> label needs a value-shaped tail.
    /// </summary>
    private static readonly string[] Labels =
    [
        "dogum tarihi", "dogum yeri", "dogum yili", "dogum", "d. tarihi", "d.tarihi", "dog. tarihi", "dog.tarihi", "yas", "yasi",
        "cinsiyet", "cinsiyeti", "medeni hal", "medeni hali", "medeni durum", "medeni durumu", "uyruk", "uyrugu", "uyrugum",
        "milliyet", "vatandaslik", "askerlik", "askerlik durumu", "askerlik hizmeti", "ehliyet", "ehliyet sinifi",
        "surucu belgesi", "din", "dini", "saglik", "saglik durumu", "engel durumu", "engellilik", "engellilik durumu",
        "engelli", "fotograf", "foto", "kan grubu", "kimlik no", "kimlik numarasi", "tc kimlik no", "tc kimlik numarasi",
        "tc kimlik", "t.c. kimlik no", "t.c. kimlik numarasi", "t.c. kimlik", "tckn", "nufus", "baba adi", "anne adi",
        "sigara", "sigara kullanimi", "vize", "vize durumu",
        "date of birth", "birth date", "birthdate", "birthday", "dob", "d.o.b.", "d.o.b", "born", "born in", "place of birth",
        "birthplace", "age", "gender", "sex", "pronouns", "marital status", "nationality", "citizenship", "visa status",
        "visa", "work permit", "military service", "military status", "military", "driving licence", "driving license",
        "driver's license", "driver's licence", "drivers license", "drivers licence", "licence", "license", "religion",
        "health", "health status", "disability", "photo", "photograph", "blood type", "blood group", "national id",
        "id number", "national insurance", "national insurance number", "ni number", "father's name", "mother's name",
        "father’s name", "mother’s name", "fathers name", "mothers name", "smoking", "smoker",
    ];

    /// <summary>
    /// Labels that are also ordinary words at the start of evidence (<i>Health and Safety Officer</i>, <i>Sağlık
    /// Bakanlığı</i>, <i>Visa Inc.</i>, <i>Photo Editor</i>, <i>Age UK</i>): without a colon they count only before a
    /// value-shaped tail (fix round 2, VERIFY R2-F1, review L-1).
    /// </summary>
    private static readonly HashSet<string> AmbiguousLabels = new(StringComparer.Ordinal)
    {
        "saglik", "foto", "fotograf", "photo", "photograph", "visa", "vize", "age", "yas", "yasi", "din", "dini", "religion",
        "military", "askerlik", "born", "gender", "sex", "cinsiyet", "cinsiyeti", "nufus", "smoking", "smoker", "sigara",
        "health", "disability", "engelli", "engellilik", "dogum", "licence", "license", "citizenship",
    };

    private static readonly HashSet<string> LicenceLabels = new(StringComparer.Ordinal) { "licence", "license" };

    private static readonly HashSet<string> GenderLabels = new(StringComparer.Ordinal) { "gender", "sex", "cinsiyet", "cinsiyeti" };

    private static readonly string[] SpacedLabels =
    [
        "dogum tarihi", "dogum yeri", "d. tarihi", "dog. tarihi", "medeni hal", "medeni hali", "medeni durumu",
        "askerlik durumu", "askerlik hizmeti", "ehliyet sinifi", "surucu belgesi", "saglik durumu", "kan grubu",
        "kimlik numarasi", "tc kimlik no", "t.c. kimlik no", "baba adi", "anne adi", "sigara kullanimi", "vize durumu",
        "date of birth", "place of birth", "born in", "marital status", "visa status", "military service", "military status",
        "driving licence", "driving license", "driver's license", "driver's licence", "blood type", "blood group",
        "father's name", "mother's name", "father’s name", "mother’s name", "national insurance",
    ];

    private const string Bullets = @"[\s\-–—•*·▪●►]*";

    private static readonly Regex LabelWithSeparator = new(
        "^" + Bullets + "(?<label>" + Alternation(Labels) + @")\s*(?<sep>[:：|\t]|-\s|–|—)(?<tail>.*)$",
        Options,
        MatchTimeout);

    private static readonly Regex SpacedLabelAtStart = new("^" + Bullets + "(?:" + Alternation(SpacedLabels) + @")\s+\S", Options, MatchTimeout);

    private static readonly Regex LabelThenValue = new("^" + Bullets + "(?<label>" + Alternation(Labels) + @")\s+(?<tail>\S.*)$", Options, MatchTimeout);

    private static readonly Regex PersonalDetailInside = new(@"(?<![\p{L}\p{N}])(?:" + Alternation(Labels) + @")\s*[:：]", Options, MatchTimeout);

    private const string Months = "ocak|subat|mart|nisan|mayis|haziran|temmuz|agustos|eylul|ekim|kasim|aralik|january|february|march|april|may|june|july|august|september|october|november|december|sept|jan|feb|mar|apr|jun|jul|aug|sep|oct|nov|dec";

    /// <summary>
    /// A value of a personal detail at the start of a tail (folded), for any label: a yes / no / none, a state of service or
    /// health, a gender, a marital status, a religion, a nationality, a visa kind, a blood group, a pronoun set. A number,
    /// a year, a range or a date is a value only for <see cref="DateLabels"/> (fix round 3, review L-1).
    /// </summary>
    [GeneratedRegex(
        @"^\s*(?:[:：|\t]|-\s|–|—)?\s*(?:(?:evet|hayir|yes|no|none|n/a|yok|var|muaf|tecilli|tecil|yapildi|yapilmadi|tamamlandi|tamamlanmadi|bitti|completed|complete|exempt|deferred|done|served|not specified|not applicable|belirtilmedi|belirtmek istemiyorum|prefer not to say|iyi|good|excellent|healthy|saglikli|ekte|attached|available|mevcut|bekar|evli|married|single|divorced|bosanmis|dul|widowed|male|female|man|woman|kadin|erkek|bay|bayan|non-binary|nonbinary|diger|other|islam|muslim|musluman|christian|hristiyan|jewish|yahudi|atheist|ateist|agnostic|agnostik|turkish|turk|t\.c\.|tc|british|irish|american|german|french|dutch|spanish|italian|polish|indian|syrian|non-smoker|nonsmoker|occasionally|icmiyorum|kullanmiyorum|kullanmaz|h-?1b|tier\s?\d|skilled worker|blue card|mavi kart|green card|work permit|calisma izni|citizen)(?![\p{L}\p{N}])|(?:ab|a|b|0|o)\s*(?:rh)?\s*[+\-](?![\p{L}\p{N}])|(?:he|she|they)/(?:him|her|them))",
        Options,
        MatchTimeoutMilliseconds)]
    private static partial Regex ValueTailPattern();

    /// <summary>A number, a year, a range or a date at the start of a tail (folded): <c>34</c>, <c>1991</c>, <c>2014 – 2015</c>, <c>March 1990</c>.</summary>
    [GeneratedRegex(@"^\s*(?:[:：|\t]|-\s|–|—)?\s*(?:\d|(?:" + Months + @")\.?(?![\p{L}\p{N}]))", Options, MatchTimeoutMilliseconds)]
    private static partial Regex DateTailPattern();

    /// <summary>
    /// The ambiguous labels whose value is a number or a date (birth, age, military service): a year or a range after
    /// <i>Visa</i>, <i>Health</i>, <i>Photo</i> or <i>Licence</i> is a project's or a job's period, not a personal detail
    /// (fix round 3, review L-1: <i>Visa 2019 – 2022</i>, <i>Health 2020 Programme lead</i>).
    /// </summary>
    private static readonly HashSet<string> DateLabels = new(StringComparer.Ordinal) { "born", "age", "dogum", "yas", "yasi", "askerlik", "military" };

    /// <summary>
    /// A driving licence's value standing as one (fix round 3, review L-1): <c>Full UK</c>, <c>clean</c>, <c>Class B</c>,
    /// <c>B sınıfı</c>, or classes (<c>B</c>, <c>A2</c>, <c>B, CE</c>) ending the tail or followed by a separator — so
    /// <i>Licence A2 English level</i> (a language level) stays.
    /// </summary>
    [GeneratedRegex(@"^\s*(?:[:：|\t]|-\s|–|—)?\s*(?:(?:full|clean)(?![\p{L}\p{N}])|class[ \t]+(?:a1|a2|b1|be|c1|c1e|ce|d1|d1e|de|a|b|c|d|f|g|m)(?![\p{L}\p{N}])|(?:a1|a2|b1|be|c1|c1e|ce|d1|d1e|de|a|b|c|d|f|g|m)(?:[ \t]*[,/&+][ \t]*(?:a1|a2|b1|be|c1|c1e|ce|d1|d1e|de|a|b|c|d|f|g|m)){0,6}(?:[ \t]+sinifi?(?![\p{L}\p{N}])|[ \t]*(?:$|[,.;:()|·\t])))", Options, MatchTimeoutMilliseconds)]
    private static partial Regex LicenceTailPattern();

    /// <summary>A gender's one-letter value: <c>F</c>, <c>M</c>, <c>K</c> (kadın), <c>E</c> (erkek).</summary>
    [GeneratedRegex(@"^\s*(?:[:：|\t]|-\s|–|—)?\s*[fmke](?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex GenderTailPattern();

    private static bool IsValueFor(string label, string tail) =>
        ValueTailPattern().IsMatch(tail)
        || (DateLabels.Contains(label) && DateTailPattern().IsMatch(tail))
        || (LicenceLabels.Contains(label) && LicenceTailPattern().IsMatch(tail))
        || (GenderLabels.Contains(label) && GenderTailPattern().IsMatch(tail))
        || (DisabilityLabels.Contains(label) && DisabilityTailPattern().IsMatch(tail))
        || IsVisaValidity(label, tail);

    private static bool IsVisaValidity(string label, string tail) => VisaLabels.Contains(label) && VisaValidityTailPattern().IsMatch(tail);

    private static readonly HashSet<string> DisabilityLabels = new(StringComparer.Ordinal) { "disability", "engelli", "engellilik" };

    private static readonly HashSet<string> VisaLabels = new(StringComparer.Ordinal) { "visa", "vize" };

    /// <summary>
    /// A degree of disability (fix round 4, review L-1: health data): <c>40%</c>, <c>%40</c>, <c>yüzde 40</c>,
    /// <c>40 percent</c>, or a number of at most three digits ending its segment, after an optional rate word
    /// (<c>oranı</c>, <c>derecesi</c>, <c>rate</c>, <c>degree</c>) — not a year or a number before other words
    /// (<i>Disability 2021 – 2023 awareness training</i>, <i>Disability 40 staff trained</i> stay).
    /// </summary>
    [GeneratedRegex(@"^\s*(?:[:：|\t]|-\s|–|—)?\s*(?:(?:orani|oraninda|derecesi|yuzdesi|rate|degree|level|percentage)[ \t]*[:：]?[ \t]*)?(?:%[ \t]*\d{1,3}(?![\p{N}])|yuzde[ \t]*\d{1,3}(?![\p{N}])|\d{1,3}(?:[.,]\d+)?[ \t]*(?:%|percent(?![\p{L}])|yuzde(?![\p{L}]))|\d{1,3}(?:[.,]\d+)?[ \t]*(?:$|[,.;:()|·\t]))", Options, MatchTimeoutMilliseconds)]
    private static partial Regex DisabilityTailPattern();

    /// <summary>
    /// A visa's validity (fix round 4, review Info): a validity word first (<c>valid until</c>, <c>until</c>,
    /// <c>expires</c>, <c>geçerli</c>, <c>geçerlilik</c>), or a year or date followed by one (<c>2026 sonuna kadar</c>,
    /// <c>2027'ye kadar geçerli</c>, <c>31.12.2026 tarihine kadar</c>) — not a range (<i>Visa 2019 – 2022</i> stays).
    /// </summary>
    [GeneratedRegex(@"^\s*(?:[:：|\t]|-\s|–|—)?\s*(?:(?:valid|validity|expires|expiring|expiry|expiration|until|till|gecerli|gecerlilik|gecerlidir)(?![\p{L}\p{N}])|(?:(?:\d{1,2}[./\-]){0,2}(?:19|20)\d{2}|(?:" + Months + @")\.?[ \t]+(?:19|20)\d{2})(?:['’][\p{L}]{1,3})?[ \t]+(?:(?:sonuna|sonu|tarihine|tarihinde|ayina|ayi|yilina|yili)[ \t]+)?(?:kadar|until|gecerli|valid)(?![\p{L}\p{N}]))", Options, MatchTimeoutMilliseconds)]
    private static partial Regex VisaValidityTailPattern();

    /// <summary>A label followed by a visa's validity counts on a line of at most this many words (<i>Vize 2026 sonuna kadar geçerli</i>).</summary>
    private const int VisaValidityWords = 8;

    /// <summary>Plain statements of family or birth status (folded): the sentence holding one is masked. Free prose beyond these stays a residual risk.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:dogumluyum|dogumlu|evliyim|bekarim|bosandim|annesiyim|babasiyim|cocuk annesi|cocuk babasi|cocuk annesiyim|cocuk babasiyim|hamileyim|dogum izni|mother of|father of|married with|maternity leave|paternity leave|parental leave|pregnant)(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex StatementPattern();

    /// <summary>The end of a sentence: <c>.</c>, <c>!</c> or <c>?</c> followed by white space.</summary>
    [GeneratedRegex(@"(?<=[.!?])\s+", Options, MatchTimeoutMilliseconds)]
    private static partial Regex SentenceEnd();

    /// <summary>A table row or a line of several details: cells and segments split at a tab, <c>|</c>, <c>·</c> or a bullet.</summary>
    [GeneratedRegex(@"[\t|·•▪●]", Options, MatchTimeoutMilliseconds)]
    private static partial Regex SegmentSeparator();

    /// <summary>
    /// Section headings, folded and bare (no bullet, no colon), a hyphen read as a space (<see cref="HeadingKey"/>): the CV
    /// header ends at the first, and a personal or references block ends at one (fix round 4, R-06: the list is how a block
    /// ends, so it holds the section names real CVs use, en + tr).
    /// </summary>
    internal static readonly HashSet<string> SectionHeadings = new(StringComparer.Ordinal)
    {
        // Fix round 6 (review round 6 M-1, R-06): synonyms of the core sections, en + tr. Inflected forms (a possessive,
        // a plural) need no entry: see SuffixForms.
        "deneyimlerim", "is deneyimlerim", "egitim bilgilerim", "yetkinliklerim", "sertifikalarim", "ogrenim durumu",
        "ogrenim bilgileri", "calisma deneyimi", "calisma deneyimleri", "is tecrubeleri", "profesyonel deneyim",
        "profesyonel tecrube", "mesleki tecrube", "is gecmisi", "calisma gecmisi", "kariyer gecmisi", "egitim hayati",
        "akademik bilgiler", "kisisel yetenekler", "kisisel beceriler", "kisisel yetkinlikler", "uzmanlik alanlari",
        "programlama dilleri", "diger",
        "experiences", "work experiences", "professional experiences", "licenses and certifications",
        "licences and certifications", "certifications and licenses", "certifications and licences", "programming languages",
        "professional background", "professional history", "employment record", "areas of expertise", "expertise",
        "technical expertise", "career summary", "skills summary", "professional skills", "personal skills",
        "key competencies", "key qualifications", "academic qualifications", "education and qualifications",
        "education history", "professional development", "other", "miscellaneous",

        // Fix round 4 (review M-1, Info): real CV section names.
        "bilgisayar bilgisi", "bilgisayar bilgileri", "bilgisayar becerileri", "bilgisayar yetkinlikleri",
        "bilgisayar programlari", "yabanci dil bilgisi", "yabanci dil bilgileri", "dil bilgisi", "dil bilgileri",
        "dil becerileri", "dil yetkinlikleri", "teknik bilgiler", "teknik bilgi", "teknik yetenekler", "teknik beceriler ve araclar",
        "kurs ve seminerler", "kurslar ve seminerler", "seminerler", "kurs ve sertifikalar", "kurslar ve sertifikalar",
        "egitimler", "aldigi egitimler", "katildigi egitimler", "sertifika", "sertifika ve belgeler", "belgeler",
        "kisisel projeler", "proje deneyimi", "projelerim", "gonullu deneyim", "gonulluluk", "gonullu faaliyetler",
        "sosyal faaliyetler", "sosyal sorumluluk", "sosyal sorumluluk projeleri", "hobiler ve ilgi alanlari",
        "ilgi alanlari ve hobiler", "ilgi alanlarim", "basarilar", "oduller ve basarilar", "odul ve basarilar",
        "yayinlar", "makaleler", "uyelikler", "dernek uyelikleri", "mesleki uyelikler", "diger bilgiler", "staj",
        "stajlar", "staj deneyimi", "staj deneyimleri", "egitim gecmisi", "akademik gecmis", "konferanslar", "sunumlar",
        "kariyer ozeti", "yetenek ve beceriler", "araclar", "teknolojiler", "kullanilan teknolojiler",
        "computer skills", "it skills", "soft skills", "key skills", "skills and competencies", "competencies",
        "core competencies", "language skills", "foreign languages", "certificates and courses",
        "certifications and courses", "courses and certifications", "courses and seminars", "seminars", "workshops",
        "training", "trainings", "training and courses", "personal projects", "side projects", "selected projects",
        "open source projects", "volunteer work", "volunteer experience", "hobbies and interests", "interests and hobbies",
        "awards and honours", "awards and honors", "honours and awards", "honors and awards", "achievements",
        "key achievements", "accomplishments", "publications", "papers", "conferences", "talks", "presentations",
        "memberships", "professional memberships", "affiliations", "professional affiliations", "tools",
        "tools and technologies", "technologies", "tech stack", "internships", "internship", "extracurricular activities",
        "activities", "leadership", "leadership experience", "teaching experience", "relevant experience",
        "academic background", "education and training", "qualifications", "professional qualifications", "patents",
        "portfolio", "additional skills", "other information",

        // Fix rounds 1–3.

        "deneyim", "deneyimler", "is deneyimi", "is deneyimleri", "mesleki deneyim", "tecrube", "tecrubeler", "is tecrubesi",
        "egitim", "egitim bilgileri", "egitim durumu", "ogrenim", "yetenekler", "beceriler", "yetkinlikler",
        "teknik yetkinlikler", "teknik beceriler", "diller", "yabanci dil", "yabanci diller", "sertifikalar", "kurslar",
        "sertifikalar ve kurslar", "projeler", "hakkimda", "ozet", "profil", "kariyer hedefi", "hobiler", "ilgi alanlari",
        "oduller", "gonullu calismalar",
        "experience", "work experience", "professional experience", "employment", "employment history", "work history",
        "career history", "education", "skills", "technical skills", "core skills", "languages", "certifications",
        "certificates", "courses", "projects", "summary", "profile", "professional summary", "about me", "objective",
        "career objective", "interests", "hobbies", "awards", "volunteering",

        // Headings of words that are not heading words alone (fix round 3, review M-2).
        "additional information", "research", "research experience", "community involvement", "open source",
        "open source contributions", "ek bilgiler", "acik kaynak", "acik kaynak katkilari", "acik kaynak projeleri",
    };

    /// <summary>Words a heading joins its heading words with (folded): not counted either way.</summary>
    internal static readonly HashSet<string> HeadingConnectors = new(StringComparer.Ordinal) { "and", "of", "the", "ve", "ile" };

    /// <summary>Headings whose whole block is personal data: personal details, contact, references (third parties).</summary>
    internal static readonly HashSet<string> PersonalHeadings = new(StringComparer.Ordinal)
    {
        "kisisel bilgiler", "kisisel bilgi", "kisisel", "kisisel detaylar", "kisisel veriler", "iletisim", "iletisim bilgileri",
        "referanslar", "referans", "referanslarim",
        "personal information", "personal details", "personal data", "personal info", "personal", "contact",
        "contact information", "contact details", "references", "referees", "reference", "referee",
    };

    /// <summary>
    /// The section headings of jobs (keys of <see cref="SectionHeadings"/>): inside such a section a singular references
    /// label directly under a job line is the job's label, not a section (fix round 6, see <see cref="IsJobReferenceLabel"/>).
    /// </summary>
    internal static readonly HashSet<string> ExperienceHeadings = new(StringComparer.Ordinal)
    {
        "deneyim", "deneyimler", "deneyimlerim", "is deneyimi", "is deneyimleri", "is deneyimlerim", "mesleki deneyim",
        "tecrube", "tecrubeler", "is tecrubesi", "is tecrubeleri", "calisma deneyimi", "calisma deneyimleri",
        "profesyonel deneyim", "profesyonel tecrube", "mesleki tecrube", "is gecmisi", "calisma gecmisi", "kariyer gecmisi",
        "staj", "stajlar", "staj deneyimi", "staj deneyimleri", "gonullu deneyim", "proje deneyimi",
        "experience", "experiences", "work experience", "work experiences", "professional experience",
        "professional experiences", "relevant experience", "employment", "employment history", "employment record",
        "work history", "career history", "professional background", "professional history", "internship", "internships",
        "leadership experience", "teaching experience", "research experience", "volunteer experience",
    };

    /// <summary>The singular references keys a job's label is written with (fix round 6).</summary>
    internal static readonly HashSet<string> ReferenceLabelKeys = new(StringComparer.Ordinal) { "referans", "reference", "referee" };

    /// <summary>
    /// The suffixes removed from the last word of a line's heading key (folded: <c>ı</c> → <c>i</c>, <c>ü</c> → <c>u</c>),
    /// at most one, leaving a stem of at least <see cref="MinStemLetters"/> letters, the result checked against the lists
    /// as written (fix round 6, R-06: a defined, finite normalisation, never a new heading word). Turkish plural and possessive: <c>-ler/-lar</c>,
    /// <c>-lerim/-larım</c>, <c>-lerimiz/-larımız</c>, <c>-leri/-ları</c> after any letter; <c>-(ı/i/u/ü)m</c>,
    /// <c>-(ı/i/u/ü)mız</c>, <c>-(ı/i/u/ü)</c> after a consonant; their buffer forms <c>-m</c>, <c>-mız</c>, <c>-sı</c>
    /// after a vowel. English plural: <c>-s</c> (not after <c>s</c>), <c>-es</c> after <c>s</c>, <c>x</c>, <c>z</c>,
    /// <c>ch</c>, <c>sh</c>.
    /// </summary>
    private static readonly (string Suffix, SuffixAfter After)[] Suffixes =
    [
        ("lerimiz", SuffixAfter.Any), ("larimiz", SuffixAfter.Any), ("lerim", SuffixAfter.Any), ("larim", SuffixAfter.Any),
        ("leri", SuffixAfter.Any), ("lari", SuffixAfter.Any), ("ler", SuffixAfter.Any), ("lar", SuffixAfter.Any),
        ("imiz", SuffixAfter.Consonant), ("umuz", SuffixAfter.Consonant), ("im", SuffixAfter.Consonant),
        ("um", SuffixAfter.Consonant), ("i", SuffixAfter.Consonant), ("u", SuffixAfter.Consonant),
        ("miz", SuffixAfter.Vowel), ("muz", SuffixAfter.Vowel), ("m", SuffixAfter.Vowel), ("si", SuffixAfter.Vowel),
        ("su", SuffixAfter.Vowel),
        ("s", SuffixAfter.NotS), ("es", SuffixAfter.Sibilant),
    ];

    private enum SuffixAfter
    {
        Any,
        Consonant,
        Vowel,
        NotS,
        Sibilant,
    }

    private const int MinStemLetters = 3;

    /// <summary>The suffixes of <see cref="Suffixes"/>, for the tests of <see cref="SuffixForms"/> (fix round 7, review round 7 Info-2).</summary>
    internal static IReadOnlyList<string> SuffixList { get; } = [.. Suffixes.Select(s => s.Suffix)];

    /// <summary>A key and each form of it with one suffix of <see cref="Suffixes"/> removed from its last word.</summary>
    internal static IEnumerable<string> SuffixForms(string key)
    {
        yield return key;
        int space = key.LastIndexOf(' ');
        string head = key[..(space + 1)];
        string word = key[(space + 1)..];
        foreach ((string suffix, SuffixAfter after) in Suffixes)
        {
            if (word.Length - suffix.Length < MinStemLetters || !word.EndsWith(suffix, StringComparison.Ordinal))
            {
                continue;
            }

            string stem = word[..^suffix.Length];
            char last = stem[^1];
            bool vowel = last is 'a' or 'e' or 'i' or 'o' or 'u';
            bool fits = after switch
            {
                SuffixAfter.Consonant => !vowel && char.IsLetter(last),
                SuffixAfter.Vowel => vowel,
                SuffixAfter.NotS => last != 's' && char.IsLetter(last),
                SuffixAfter.Sibilant => last is 's' or 'x' or 'z' || stem.EndsWith("ch", StringComparison.Ordinal) || stem.EndsWith("sh", StringComparison.Ordinal),
                _ => char.IsLetter(last),
            };
            if (fits)
            {
                yield return head + stem;
            }
        }
    }

    /// <summary>
    /// Words that make a short line a section heading the lists above do not know (folded), so a personal block ends there
    /// (fix round 2, VERIFY R2-F1: <i>Open-source contributions</i>) — only when every word of the line is one (fix round
    /// 4, R-06: <i>Training Manager</i>, <i>Eğitim Fakültesi</i> and <i>Kariyer Merkezi</i> are a referee's title or
    /// institution, not a heading; see <see cref="IsHeadingWordsLine"/>). Never a word that also forms an institution's name
    /// (fix round 3, review M-2: <i>Orta Doğu Teknik Üniversitesi</i>, <i>Open University</i> and the label line <i>Work
    /// permit</i> ended a references or personal block, and the referee or value after them was kept): <i>teknik</i>,
    /// <i>open</i>, <i>work</i>, <i>community</i>, <i>research</i>, <i>açık</i>, <i>kaynak</i>, <i>ek</i>, <i>bilgiler</i>,
    /// <i>additional</i> and <i>information</i> are not heading words; the headings they form are listed whole.
    /// </summary>
    internal static readonly HashSet<string> HeadingWords = new(StringComparer.Ordinal)
    {
        "experience", "employment", "history", "career", "education", "training", "skills", "competencies",
        "languages", "certifications", "certificates", "courses", "projects", "project", "contributions", "source",
        "publications", "papers", "talks", "conferences", "presentations", "awards", "honours", "honors", "achievements",
        "accomplishments", "volunteering", "volunteer", "activities", "interests", "hobbies", "memberships", "affiliations",
        "teaching", "leadership", "summary", "profile", "objective", "portfolio", "patents", "tools",
        "technologies", "highlights",
        "deneyim", "deneyimi", "deneyimler", "tecrube", "egitim", "egitimler", "beceriler", "yetenekler", "yetkinlikler",
        "diller", "sertifikalar", "kurslar", "projeler", "katkilar", "calismalar", "yayinlar", "konferanslar", "sunumlar",
        "oduller", "basarilar", "gonullu", "faaliyetler", "etkinlikler", "hobiler", "uyelikler", "arastirma", "ozet",
        "profil", "hakkimda", "mesleki", "kariyer",
    };

    /// <summary>Where the reading is, across the sections of one CV: in the header, in a personal block, after labels.</summary>
    private sealed class Blocks
    {
        public int HeaderLeft { get; set; } = HeaderLines;

        public int PersonalLeft { get; set; }

        /// <summary>Labels alone on their lines still waiting for their value lines (review I-3: across a page too).</summary>
        public int PendingValues { get; set; }

        /// <summary>The last listed section heading read was a jobs section (<see cref="ExperienceHeadings"/>; fix round 6).</summary>
        public bool InExperience { get; set; }

        /// <summary>The open block is a job's references label: it ends at a work-date range (fix round 7).</summary>
        public bool JobLabel { get; set; }

        /// <summary>The open block is an uncapped references block (fix round 7, review round 7 Low-1).</summary>
        public bool InReferences { get; set; }
    }

    /// <summary>
    /// The lines replaced whole by the personal-detail marker; <paramref name="labelOnly"/> gets, for a references label
    /// with its value on the same line, the label to keep before the marker (fix round 7, VERIFY R5-F1).
    /// </summary>
    private static bool[] WholeLines(string[] lines, Blocks blocks, Action? deadline, string?[] labelOnly)
    {
        bool[] whole = new bool[lines.Length];
        bool previousBlank = true; // a page starts as after a blank line
        for (int i = 0; i < lines.Length; i++)
        {
            deadline?.Invoke();
            string folded = Fold(lines[i]).Text;
            string bare = Bare(folded);
            if (bare.Length == 0)
            {
                previousBlank = true;
                continue;
            }

            bool afterBlank = previousBlank;
            previousBlank = false;

            if (OnRequestPattern().IsMatch(bare))
            {
                continue;
            }

            string key = HeadingKey(bare);
            bool personalHeading = IsListed(PersonalHeadings, key);

            // A one-word value after labels waiting for it (`Cinsiyet` / `Diğer`) is the value, not a heading (fix round 6).
            bool pendingValue = blocks.PendingValues > 0 && WordCount(bare) == 1 && ValueTailPattern().IsMatch(bare);
            if (!pendingValue && (personalHeading || IsListed(SectionHeadings, key) || (blocks.PersonalLeft > 0 && IsHeadingWordsLine(lines[i], bare))))
            {
                bool references = personalHeading && IsListed(ReferencesHeadings, key);
                bool jobLabel = references && IsJobReferenceLabel(lines[i], key, blocks, afterBlank);

                // A personal or contact heading inside an uncapped references block keeps it uncapped (fix round 7,
                // review round 7 Low-1): the referees after it are still third parties' data.
                bool nested = personalHeading && blocks.PersonalLeft > 0 && blocks.InReferences;
                blocks.HeaderLeft = 0;
                blocks.PersonalLeft = !personalHeading ? 0
                    : jobLabel ? JobLabelLines
                    : references || nested ? int.MaxValue
                    : BlockLines;
                blocks.PendingValues = 0;
                blocks.InExperience = jobLabel || (!personalHeading && IsListed(ExperienceHeadings, key));
                blocks.JobLabel = jobLabel;
                blocks.InReferences = personalHeading && !jobLabel && (references || nested);
                continue;
            }

            if (blocks.JobLabel && blocks.PersonalLeft > 0 && WorkDateRangePattern().IsMatch(folded))
            {
                // The next job: a job label's block ends here and the line is read as any other (fix round 7, VERIFY R5-F2).
                blocks.PersonalLeft = 0;
                blocks.JobLabel = false;
            }

            if (Labels.Contains(bare, StringComparer.Ordinal)
                && (!AmbiguousLabels.Contains(bare) || blocks.PendingValues > 0 || blocks.PersonalLeft > 0 || NextIsValueOrLabel(lines, i, bare)))
            {
                // A label alone on its line (a sidebar, a table read column by column, a label column beside a value
                // column): its value is one of the next lines, after any further labels of the run.
                whole[i] = true;
                blocks.PendingValues = Math.Min(MaxPendingValues, blocks.PendingValues + 1);
                blocks.PersonalLeft = Math.Max(0, blocks.PersonalLeft - 1);
                continue;
            }

            if (blocks.PendingValues > 0)
            {
                whole[i] = true;
                blocks.PendingValues--;
                blocks.PersonalLeft = Math.Max(0, blocks.PersonalLeft - 1);
                continue;
            }

            if (blocks.PersonalLeft > 0)
            {
                blocks.PersonalLeft--;
                whole[i] = true;
                continue;
            }

            labelOnly[i] = ReferenceValueLabel(lines[i], bare);

            if (blocks.HeaderLeft > 0)
            {
                blocks.HeaderLeft--;
                whole[i] |= HasStandaloneFullDate(folded);
            }

            whole[i] |= IsPersonalDetailLine(folded);
        }

        return whole;
    }

    /// <summary>
    /// A references label with its value on the same line (<c>Referans: &lt;name&gt; — &lt;title&gt;, &lt;phone&gt;</c>,
    /// <c>Reference: &lt;name&gt;, &lt;title&gt; at &lt;company&gt;</c>): the label as written, up to its colon, to keep
    /// before the marker; the value is masked whole (fix round 7, VERIFY R5-F1). A line saying references are given on
    /// request stays. Null for any other line.
    /// </summary>
    private static string? ReferenceValueLabel(string original, string bare)
    {
        Match match = ReferenceValuePattern().Match(bare);
        if (!match.Success || !ReferencesHeadings.Contains(match.Groups["key"].Value) || OnRequestPattern().IsMatch(match.Groups["tail"].Value))
        {
            return null;
        }

        int colon = original.IndexOfAny([':', '：']);
        return colon < 0 ? null : original[..(colon + 1)];
    }

    /// <summary>A one-word label, a colon and a value (folded, bare): the label is checked against <see cref="ReferencesHeadings"/>.</summary>
    [GeneratedRegex(@"^(?<key>\p{L}+)[ \t]*[:：][ \t]*(?<tail>\S.*)$", Options, MatchTimeoutMilliseconds)]
    private static partial Regex ReferenceValuePattern();

    /// <summary>
    /// A work-date range (folded): a year, optionally after a month or <c>MM/</c>, then a dash or <i>to</i> / <i>until</i>,
    /// then a year in the same forms or an open end (<i>present</i>, <i>current</i>, <i>halen</i>, <i>günümüz</i>,
    /// <i>devam ediyor</i>, …): <c>2017 – 2021</c>, <c>Mart 2017 – Mart 2021</c>, <c>03/2017 – 03/2021</c>,
    /// <c>Jan 2019 – Present</c>, <c>2021 – devam ediyor</c>. It ends a job label's block (fix round 7, VERIFY R5-F2).
    /// </summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:(?:" + Months + @")\.?[ \t]+|\d{1,2}[./])?(?:19|20)\d{2}(?:[ \t]*[-–—][ \t]*|[ \t]+(?:to|until|till)[ \t]+)(?:(?:(?:" + Months + @")\.?[ \t]+|\d{1,2}[./])?(?:19|20)\d{2}(?![\p{N}])|(?:present|current|now|today|date|ongoing|halen|hala|gunumuz|devam ediyor|devam|simdi|su an)(?![\p{L}\p{N}]))", Options, MatchTimeoutMilliseconds)]
    private static partial Regex WorkDateRangePattern();

    /// <summary>Whether the next non-empty line is a label too, or a value of <paramref name="label"/>.</summary>
    private static bool NextIsValueOrLabel(string[] lines, int index, string label)
    {
        int next = Array.FindIndex(lines, index + 1, l => l.Trim().Length > 0);
        if (next < 0)
        {
            return false;
        }

        string folded = Fold(lines[next]).Text;
        return Labels.Contains(Bare(folded), StringComparer.Ordinal) || IsValueFor(label, folded);
    }

    /// <summary>
    /// The key a line is looked up by in the heading lists: the bare folded line (case folded incl. Turkish, no bullet, no
    /// trailing colon) with every hyphen, dash, slash or underscore read as a space, an <c>&amp;</c> given spaces on both
    /// sides (fix round 5, review round 5 I-4: <i>Courses&amp;Seminars</i>), and white space made single spaces.
    /// </summary>
    private static string HeadingKey(string bare)
    {
        var key = new StringBuilder(bare.Length + 8);
        foreach (char c in bare)
        {
            if (c == '&')
            {
                key.Append(" & ");
                continue;
            }

            key.Append(c is '-' or '–' or '—' or '/' or '_' ? ' ' : c);
        }

        return string.Join(' ', key.ToString().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Whether <paramref name="key"/> is in <paramref name="headings"/>, <c>&amp;</c> read as <i>and</i> or <i>ve</i>: the
    /// key or one of its <see cref="SuffixForms"/> (one suffix removed from its last word) is a listed key as written —
    /// the list is never inflected, so a suffix form can only reach a listed heading (fix round 6: <i>Deneyimlerim</i> →
    /// <i>deneyim</i>, <i>Eğitim Bilgilerim</i> → <i>eğitim bilgileri</i>, <i>Experiences</i> → <i>experience</i>).
    /// </summary>
    private static bool IsListed(HashSet<string> headings, string key)
    {
        IEnumerable<string> keys = key.Contains(" & ", StringComparison.Ordinal)
            ? [key, key.Replace(" & ", " and ", StringComparison.Ordinal), key.Replace(" & ", " ve ", StringComparison.Ordinal)]
            : [key];
        return keys.SelectMany(SuffixForms).Any(headings.Contains);
    }

    /// <summary>
    /// A references heading that is a job's label, not a section (fix round 6, review round 6 M-1): the singular key
    /// (<c>Referans:</c>, <c>Reference:</c>, <c>Referee:</c>) with a trailing colon, not in capitals, inside a jobs
    /// section (<see cref="ExperienceHeadings"/>), directly after a line of it (no blank line before it, not the first
    /// line of a page). Its block ends at a work-date range, a listed heading or after <see cref="JobLabelLines"/> lines
    /// (fix round 7); any other references heading opens the uncapped block.
    /// </summary>
    private static bool IsJobReferenceLabel(string original, string key, Blocks blocks, bool afterBlank)
    {
        string text = original.TrimEnd();
        return blocks.InExperience
            && !afterBlank
            && ReferenceLabelKeys.Contains(key)
            && text.Length > 0 && text[^1] is ':' or '：'
            && text.Any(char.IsLower);
    }

    /// <summary>
    /// A heading the lists do not know, the only unlisted line that ends a personal or references block (fix round 4,
    /// R-06: no guess that a line "looks like" a heading — a share of heading words let a referee's title or institution
    /// such as <i>Training Manager</i> or <i>Eğitim Fakültesi</i> end the block, review round 4 M-1): not a label line
    /// (checked first, fix round 3), starting with a capital, one to five words of letters (a hyphen, <c>&amp;</c> or
    /// <c>/</c> between them), and <b>every</b> word, connectors aside, a heading word.
    /// </summary>
    private static bool IsHeadingWordsLine(string original, string bare)
    {
        if (IsLabelLine(bare))
        {
            return false;
        }

        string text = original.Trim().TrimEnd(':', '：').Trim();
        if (text.Length == 0 || !char.IsUpper(text[0]) || text.Any(c => !(char.IsLetter(c) || c is ' ' or '-' or '&' or '/' or '\'' or '’')))
        {
            return false;
        }

        string[] words = [.. bare.Split([' ', '-', '&', '/'], StringSplitOptions.RemoveEmptyEntries).Where(w => !HeadingConnectors.Contains(w))];
        return words.Length is >= 1 and <= 5 && words.All(HeadingWords.Contains);
    }

    /// <summary>A line starting with a label (alone, before a separator, or before its value): never a heading.</summary>
    private static bool IsLabelLine(string bare) =>
        Labels.Contains(bare, StringComparer.Ordinal) || LabelWithSeparator.IsMatch(bare) || LabelThenValue.IsMatch(bare) || SpacedLabelAtStart.IsMatch(bare);

    /// <summary>
    /// A line saying references are given on request (folded, the whole line): not a personal detail, kept also inside a
    /// references block (fix round 3, VERIFY R3-F3).
    /// </summary>
    [GeneratedRegex(@"^(?:(?:references|referees|referanslar|referanslarim|referans)[ \t]+)?(?:(?:are|will be)[ \t]+)?(?:(?:available|furnished|provided|supplied)[ \t]+(?:on|upon)[ \t]+request|(?:istenildiginde|istendiginde|talep[ \t]+halinde|talep[ \t]+edildiginde|istek[ \t]+uzerine)[ \t]+(?:sunulacaktir|verilecektir|sunulabilir|verilebilir|iletilecektir|paylasilacaktir))[ \t]*\.?$", Options, MatchTimeoutMilliseconds)]
    private static partial Regex OnRequestPattern();

    private static bool IsPersonalDetailLine(string folded)
    {
        if (PersonalDetailInside.IsMatch(folded))
        {
            return true;
        }

        string[] segments = [.. SegmentSeparator().Split(folded).Select(s => s.Trim()).Where(s => s.Length > 0)];
        for (int s = 0; s < segments.Length; s++)
        {
            string segment = segments[s];
            if (SpacedLabelAtStart.IsMatch(segment) || TcNumberPattern().IsMatch(segment))
            {
                return true;
            }

            if (LabelWithSeparator.Match(segment) is { Success: true } separated
                && (!AmbiguousLabels.Contains(Spaces(separated.Groups["label"].Value))
                    || separated.Groups["sep"].Value.Trim() is ":" or "："
                    || IsValueFor(Spaces(separated.Groups["label"].Value), separated.Groups["tail"].Value)))
            {
                return true;
            }

            if (WordCount(segment) <= ShortLineWords
                && LabelThenValue.Match(segment) is { Success: true } labelled
                && (!AmbiguousLabels.Contains(Spaces(labelled.Groups["label"].Value)) || IsValueFor(Spaces(labelled.Groups["label"].Value), labelled.Groups["tail"].Value)))
            {
                return true;
            }

            if (WordCount(segment) <= VisaValidityWords
                && LabelThenValue.Match(segment) is { Success: true } visa
                && IsVisaValidity(Spaces(visa.Groups["label"].Value), visa.Groups["tail"].Value))
            {
                return true;
            }

            string bare = Bare(segment);
            if (s + 1 < segments.Length && Labels.Contains(bare, StringComparer.Ordinal)
                && (!AmbiguousLabels.Contains(bare) || IsValueFor(bare, segments[s + 1])))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A label as matched, its white space made single spaces (<c>date\s+of\s+birth</c> matched "date  of birth").</summary>
    private static string Spaces(string label) => string.Join(' ', label.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary><c>TC 10000000146</c>, <c>T.C.: …</c>: the short form counts before a number only (<c>T.C. Ziraat Bankası</c> is an employer).</summary>
    [GeneratedRegex(@"^[\s\-–—•*·▪●►]*t\.?\s?c\.?\s*[:：|\t]?\s*\d", Options, MatchTimeoutMilliseconds)]
    private static partial Regex TcNumberPattern();

    private static int WordCount(string text) => text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));

    /// <summary>
    /// The folded line without leading bullets, a trailing colon and surrounding white space; trimmed in code, not by a
    /// pattern (a pattern anchored at the end of a long run of spaces was quadratic, review M-3).
    /// </summary>
    private static string Bare(string folded) => folded.TrimStart(' ', '\t', '-', '–', '—', '•', '*', '·', '▪', '●', '►', ' ').TrimEnd(' ', '\t', ':', '：', ' ');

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

    [GeneratedRegex(@"(?<![\p{N}])(?:\d{1,2}[./\-]\d{1,2}[./\-](?:19|20)\d{2}|(?:19|20)\d{2}[-/.]\d{1,2}[-/.]\d{1,2}|\d{1,2}\.?\s+(?:" + Months + @")\.?,?\s+(?:19|20)\d{2}|(?:" + Months + @")\.?\s+\d{1,2},?\s+(?:19|20)\d{2})(?![\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex FullDatePattern();

    /// <summary>A plain statement of family or birth status masks its sentence, not its line or paragraph (fix round 2, VERIFY R2-F1).</summary>
    private static string MaskStatements(string line)
    {
        if (!StatementPattern().IsMatch(Fold(line).Text))
        {
            return line;
        }

        var result = new StringBuilder(line.Length);
        int start = 0;
        foreach (Match? end in SentenceEnd().Matches(line).Cast<Match?>().Append(null))
        {
            int stop = end?.Index ?? line.Length;
            string sentence = line[start..stop];
            string lead = sentence[..(sentence.Length - sentence.TrimStart().Length)];
            result.Append(StatementPattern().IsMatch(Fold(sentence).Text) ? lead + PersonalDetailMarker : sentence);
            if (end is not null)
            {
                result.Append(end.Value);
                start = end.Index + end.Length;
            }
        }

        return result.ToString();
    }

    // ---- Addresses -------------------------------------------------------------------------------------------------

    /// <summary>
    /// An address line (spec 0015, Clarify; fix round 2, VERIFY R2-F1: an address word alone is not an address — <i>road
    /// map</i>, <i>St. Andrews</i>, <i>Daire Başkanlığı</i> and <i>ISO 27001</i> are evidence): a labelled address; a
    /// Turkish street or quarter word (an abbreviation after its name); a door or flat number (<c>No: 12</c>,
    /// <c>Daire 4</c>, <c>Apt 3</c>); a house number before a street's capitalized name and its street word; or a postcode
    /// beside its city at the end of a segment.
    /// </summary>
    private static bool IsAddressLine(string original)
    {
        if (TurkishStreetAbbreviation().Matches(original).Any(m => char.IsUpper(m.Groups["name"].Value[0]) || char.IsDigit(m.Groups["name"].Value[0])))
        {
            return true;
        }

        string folded = Fold(original).Text;
        return AddressLabelPattern().IsMatch(folded)
            || TurkishStreetWordPattern().IsMatch(folded)
            || DoorNumberPattern().IsMatch(folded)
            || EnglishStreetPattern().IsMatch(original)
            || PostcodePattern().IsMatch(original);
    }

    [GeneratedRegex(@"^[\s\-–—•*·▪●►]*(?:adres|adresi|ev adresi|address|home address)\s*(?:[:：|\t]|-\s|–|—)", Options, MatchTimeoutMilliseconds)]
    private static partial Regex AddressLabelPattern();

    /// <summary>Turkish street and quarter words written out (folded), as whole words: rare outside an address.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:mahallesi|caddesi|sokak|sokagi|bulvari|apartmani)(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex TurkishStreetWordPattern();

    /// <summary>A Turkish street abbreviation after its name (<c>Bağlarbaşı Mah.</c>, <c>Gül Sk.</c>, <c>1453 Sk.</c>), not inside a word (<c>CI/CD.</c>).</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?<name>[\p{L}\p{N}][\p{L}\p{N}'’\-]*)\.?[ \t]+(?i:mah|mh|cad|cd|sk|sok|blv)\.(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex TurkishStreetAbbreviation();

    /// <summary>A door, floor or flat number (folded): <c>No: 12</c>, <c>Kat: 3</c>, <c>Daire 4</c>, <c>Apt. 3</c> at the end of a segment.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:no|kat)\s*:\s*\d|(?<![\p{L}\p{N}])daire\s*:?\s*\d|(?<![\p{L}\p{N}])apt\.?[ \t]+(?:no\.?\s*)?:?\s*\d{1,4}[a-z]?\s*(?:$|[,/;·|])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex DoorNumberPattern();

    /// <summary>A house number, the street's capitalized name and its street word: <c>221 Fictional Street</c>, <c>4 Mill Road</c>, <c>12 Oak Avenue</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])\d{1,5}[A-Za-z]?,?[ \t]+(?:\p{Lu}[\p{L}'’\-]*\.?[ \t]+){1,3}(?i:street|st|road|rd|avenue|ave|lane|ln|drive|close|crescent|terrace|boulevard|blvd|place|square|court|way)(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex EnglishStreetPattern();

    /// <summary>
    /// A postcode beside its city, at the end of a segment (on the original text: a place name is capitalized): a
    /// five-digit code before a city (<c>34710 Kadıköy/İstanbul</c>) or after one (<c>Ankara 06420</c>,
    /// <c>Springfield, IL 62704</c>), not after a standard's name in capitals (<c>ISO 27001</c>); or a United Kingdom
    /// postcode (<c>SW1A 1AA</c>).
    /// </summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}.,])(?<!\p{Lu}{2,}[\s\-/:]*)\d{5}(?![\p{N}.,])[ \t]*,?[ \t]*\p{Lu}\p{Ll}+(?:[ \t]*/[ \t]*\p{Lu}\p{Ll}+)?[ \t]*(?:$|[,·|;)])|(?<![\p{L}])\p{Lu}\p{Ll}{2,},?[ \t]*(?:[A-Z]{2}[ \t]+)?\d{5}(?:-\d{4})?(?![\p{N}])[ \t]*(?:$|[,·|;)])|(?<![\p{L}\p{N}])[A-Z]{1,2}\d[A-Z\d]?\s?\d[A-Z]{2}(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex PostcodePattern();

    // ---- Contact data and links -----------------------------------------------------------------------------------

    /// <summary>An e-mail address; it starts where a run of address characters starts (linear on a long run, review M-3).</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}._%+\-])[\p{L}\p{N}._%+\-]+@[\p{L}\p{N}\-]+(?:\.[\p{L}\p{N}\-]+)*\.\p{L}{2,}", Options, MatchTimeoutMilliseconds)]
    private static partial Regex EmailPattern();

    /// <summary>
    /// A handle after a platform's name, with or without <c>@</c>: after a separator (<c>Instagram: aysenur.y</c>,
    /// <c>Skype: live:x</c>), or after a space when it looks like a handle (<c>skype olly_b</c>: a digit, <c>_</c>,
    /// <c>.</c>, <c>:</c> or <c>@</c>) or, after a platform people write handles for, when it is a lower-case word that ends
    /// its segment and is no ordinary word (<c>GitHub kedogruel</c>; <c>GitHub Actions</c>, <c>GitHub and GitLab</c> stay).
    /// </summary>
    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}])(?<label>instagram|insta|skype|twitter\s*/\s*x|x\s*/\s*twitter|twitter|github|gitlab|bitbucket|linkedin|telegram|tiktok|facebook|medium|behance|dribbble|stackoverflow|kaggle|discord|mastodon|threads|youtube)(?<sep>\s*[:：|]\s*|\s+[-–]\s+|\s+)(?<handle>@?[\p{L}\p{N}_.:\-/]*[\p{L}\p{N}_])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex PlatformHandlePattern();

    private static readonly HashSet<string> HandlePlatforms = new(StringComparer.OrdinalIgnoreCase)
    {
        "instagram", "insta", "skype", "twitter", "github", "gitlab", "bitbucket", "linkedin", "telegram", "tiktok", "behance",
        "dribbble", "stackoverflow", "kaggle", "mastodon",
    };

    /// <summary>Ordinary words after a platform's name (folded): never a handle.</summary>
    private static readonly HashSet<string> OrdinaryWords = new(StringComparer.Ordinal)
    {
        "and", "or", "to", "for", "with", "in", "on", "at", "the", "a", "an", "as", "of", "by", "via", "from", "ve", "ile",
        "veya", "icin", "de", "da", "actions", "action", "pages", "copilot", "repos", "repo", "repository", "repositories",
        "profile", "profili", "profilim", "account", "hesabi", "hesabim", "page", "sayfasi", "channel", "kanali", "projects",
        "project", "packages", "issues", "workflows", "ci", "enterprise", "runners", "ads", "api", "apis", "marketplace",
        "codespaces", "discussions", "sponsors", "gist", "gists", "wiki", "groups", "group", "learning", "premium", "recruiter",
        "sales", "campaigns", "stories", "reels", "posts", "content", "analytics", "uzerinden", "uzerinde", "competitions",
        "notebooks", "datasets", "grandmaster", "master", "expert",
    };

    private static string PlatformHandle(Match match, string line)
    {
        string label = match.Groups["label"].Value;
        string handle = match.Groups["handle"].Value;
        bool separated = match.Groups["sep"].Value.Trim().Length > 0;
        bool looksLikeHandle = handle.Any(c => char.IsAsciiDigit(c) || c is '_' or '.' or ':' or '@');
        string rest = line[(match.Index + match.Length)..].TrimStart(' ', '\t');
        bool lowerCaseWordEndingItsSegment = HandlePlatforms.Contains(label)
            && handle.Length >= 3
            && handle.All(c => char.IsLower(c) || char.IsAsciiDigit(c) || c is '-' or '_' or '.')
            && !OrdinaryWords.Contains(Fold(handle).Text)
            && (rest.Length == 0 || rest[0] is '·' or '|' or ',' or ';' or ')' or '•' or '/');
        return separated || looksLikeHandle || lowerCaseWordEndingItsSegment
            ? label + match.Groups["sep"].Value + LinkMarker
            : match.Value;
    }

    /// <summary>
    /// A platform's label at the end of a line and its handle at the start of the next (a PDF wrap: <c>Twitter:</c> /
    /// <c>cal_builds</c>, VERIFY R2-F4): the handle is masked.
    /// </summary>
    private static void JoinWrappedHandles(string[] lines)
    {
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            string line = lines[i];
            if (!WrappedPlatformLabel().Match(line, Math.Max(0, line.Length - 40)).Success)
            {
                continue;
            }

            int next = Array.FindIndex(lines, i + 1, l => l.Trim().Length > 0);
            if (next > 0 && FirstHandle().Match(lines[next]) is { Success: true } handle)
            {
                Group value = handle.Groups["handle"];
                lines[next] = lines[next][..value.Index] + LinkMarker + lines[next][(value.Index + value.Length)..];
            }
        }
    }

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}])(?:instagram|insta|skype|twitter\s*/\s*x|x\s*/\s*twitter|twitter|github|gitlab|bitbucket|linkedin|telegram|tiktok|facebook|medium|behance|dribbble|stackoverflow|kaggle|discord|mastodon|threads|youtube)\s*[:：]\s*$", Options, MatchTimeoutMilliseconds)]
    private static partial Regex WrappedPlatformLabel();

    [GeneratedRegex(@"^[ \t]*(?<handle>@?[\p{L}\p{N}_.\-]*[\p{L}\p{N}_])(?![\p{L}\p{N}_.\-@])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex FirstHandle();

    [GeneratedRegex(@"(?i)\b(?:https?|ftp)://[^\s<>()\[\]""]+[^\s<>()\[\]"".,;:!?]", Options, MatchTimeoutMilliseconds)]
    private static partial Regex SchemeLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/])www\.[^\s<>()\[\]""]+[^\s<>()\[\]"".,;:!?]", Options, MatchTimeoutMilliseconds)]
    private static partial Regex WwwLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)?(?:linkedin|github|gitlab|bitbucket|behance|dribbble|medium|twitter|x|instagram|facebook|stackoverflow|kaggle|youtube|t)\.(?:com|me|io|co)(?:/[^\s<>()\[\]""]*[^\s<>()\[\]"".,;:!?])?(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex KnownSiteLinkPattern();

    [GeneratedRegex(@"(?i)(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)+(?:com|net|org|io|dev|me|co|tr|info|biz|app|ai|edu|gov|uk|de|eu|page|site|xyz)(?:\.[a-z]{2})?/[^\s<>()\[\]""]*[^\s<>()\[\]"".,;:!?]?", Options, MatchTimeoutMilliseconds)]
    private static partial Regex PathLinkPattern();

    /// <summary>
    /// A bare domain in lower case (<c>ayse.dev</c>, <c>northwind.co.uk</c>, <c>ornek.com.tr</c>); a skill written in
    /// capitals (<c>ASP.NET</c>) is not a link.
    /// </summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}.@/\-])(?:[a-z0-9\-]+\.)+(?:(?:com|net|org|io|dev|me|info|app|page|site|xyz)(?:\.tr)?|(?:co|com|org|net|ac|gov|ltd|plc|gen|web|bel|biz|edu|k12)\.(?:uk|tr|au|nz|za|in|jp|kr|br))(?![\p{L}\p{N}/@])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex BareDomainPattern();

    /// <summary>A word with dots in any case (<c>Brennan-Hartley.co.uk</c>): a link when it holds a part of the recorded name.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}.@/\-\[])[\p{L}\p{N}\-]+(?:\.[\p{L}\p{N}\-]+)*\.\p{L}{2,6}(?![\p{L}\p{N}@])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex DomainPattern();

    [GeneratedRegex(@"(?<![\p{L}\p{N}._%+\-@/\[])@[A-Za-z0-9_](?:[A-Za-z0-9_.]*[A-Za-z0-9_])?", Options, MatchTimeoutMilliseconds)]
    private static partial Regex HandlePattern();

    /// <summary>
    /// A pronoun set, labelled or not (folded; fix round 2, VERIFY R2-F5: a gender proxy): <c>(she/her)</c>,
    /// <c>he/him</c>, <c>(they/them)</c>, and the Turkish <c>(o/onu)</c> in brackets.
    /// </summary>
    [GeneratedRegex(@"\(\s*(?:she|he|they|ze|xe)\s*/\s*(?:her|him|them|hers|his|theirs|zir|xem)(?:\s*/\s*(?:hers|his|theirs|zirs|xyrs))?\s*\)|(?<![\p{L}\p{N}/])(?:she/her|he/him|they/them|she/they|he/they)(?:/(?:hers|his|theirs))?(?![\p{L}\p{N}/])|\(\s*o\s*/\s*onun?\s*\)", Options, MatchTimeoutMilliseconds)]
    private static partial Regex PronounPattern();

    // ---- National ids ----------------------------------------------------------------------------------------------

    /// <summary>Eleven digits standing alone, the first not 0: a Turkish national id when its checksum holds.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])[1-9]\d{10}(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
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
    [GeneratedRegex(@"(?<![\p{L}\p{N}])[A-Z]{2}\s?\d{2}\s?\d{2}\s?\d{2}\s?[A-D](?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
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
    /// A phone number a PDF wrap or a DOCX line break split (<c>0 532 987 65</c> / <c>43</c>, <c>+1 202 555</c> /
    /// <c>0143</c>): when the digits ending one line and those starting the next make one phone number, and the first part
    /// alone does not — or is one of fewer than ten digits, so the whole number is longer (VERIFY R2-F5) — both parts are
    /// masked. The tail is looked for in a line's last 25 characters only (review M-3).
    /// </summary>
    private static void JoinSplitPhones(string[] lines, Context context)
    {
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            Match tail = PhoneTailPattern().Match(lines[i], Math.Max(0, lines[i].Length - 25));
            Match head = PhoneHeadPattern().Match(lines[i + 1]);
            if (!tail.Success || !head.Success || DigitCount(tail.Value) < 5)
            {
                continue;
            }

            string joined = tail.Value.Trim() + " " + head.Groups["head"].Value;
            bool tailIsPhone = IsWholePhone(tail.Value, context);
            if (IsWholePhone(joined, context) && (!tailIsPhone || (DigitCount(tail.Value) < 10 && DigitCount(joined) is >= 10 and <= 15)))
            {
                Group digits = head.Groups["head"];
                lines[i] = lines[i][..tail.Index] + (tail.Value.StartsWith(' ') ? " " : string.Empty) + PhoneMarker;
                lines[i + 1] = lines[i + 1][..digits.Index] + PhoneMarker + lines[i + 1][(digits.Index + digits.Length)..];
            }
        }
    }

    [GeneratedRegex(@"(?<![\p{L}\p{N}])\s?\+?\(?\d[\d\s().\-]*\d\s*$", Options, MatchTimeoutMilliseconds)]
    private static partial Regex PhoneTailPattern();

    /// <summary>The digits starting a line: groups of digits and phone separators, one space or tab between groups (no lazy loop, review M-3).</summary>
    [GeneratedRegex(@"^[ \t]*(?<head>\d[\d().\-]*(?:[ \t]+[\d().\-]+)*)", Options, MatchTimeoutMilliseconds)]
    private static partial Regex PhoneHeadPattern();

    /// <summary>A run of digits with phone separators, for finding the recorded phone in any spelling.</summary>
    [GeneratedRegex(@"\+?\(?\d[\d\s().\-/]*\d\)?", Options, MatchTimeoutMilliseconds)]
    private static partial Regex DigitRunPattern();

    /// <summary><c>+90 532 123 45 67</c>, <c>+90 (532) 123-45-67</c>, <c>+44 20 7946 0958</c>, <c>+4915112345678</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}+])\+\s?\d{1,3}(?:[\s.\-]?\(?\d{1,4}\)?){1,6}(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex InternationalPhonePattern();

    /// <summary><c>0532 123 45 67</c>, <c>0 (532) 123 45 67</c>, <c>0532.123.45.67</c>, <c>0532-123-45-67</c>, <c>05321234567</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])0\s?\(?\d{3}\)?[\s.\-]?\d{3}[\s.\-]?\d{2}[\s.\-]?\d{2}(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex TurkishPhonePattern();

    /// <summary>A Turkish mobile number without its leading 0: <c>532 123 45 67</c>, <c>(532) 123 4567</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])\(?5\d{2}\)?[\s.\-]?\d{3}[\s.\-]?\d{2}[\s.\-]?\d{2}(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex TurkishMobilePattern();

    /// <summary>Three, three and four digits: <c>(212) 555-0147</c>, <c>212.555.0147</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])\(?\d{3}\)?[\s.\-]\d{3}[\s.\-]\d{4}(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex GroupedPhonePattern();

    /// <summary>A United Kingdom number with its trunk 0: <c>(020) 7946 1234</c>, <c>01632 960123</c>, <c>07700 900123</c>.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])\(?0\d{2,4}\)?[\s.\-]?\d{3,4}[\s.\-]?\d{3,4}(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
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
                : new Regex(@"(?<![\p{L}\p{N}])(?:" + string.Join('|', nameForms.Select(Regex.Escape)) + @")(?![\p{L}\p{N}])", Options, MatchTimeout);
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

    /// <summary>
    /// A letter-spaced name a wrap split (<c>C A L   P</c> / <c>R I T C H A R D</c>, VERIFY R2-F4): when the single letters
    /// ending one line and those starting the next spell a form of the recorded name, both parts are the name.
    /// </summary>
    private static void JoinWrappedLetterSpacedNames(string[] lines, Context context)
    {
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            List<int> tail = SpacedLettersAtEnd(lines[i]);
            (int headEnd, string headLetters) = SpacedLettersAtStart(lines[i + 1]);
            if (tail.Count == 0 || headLetters.Length == 0)
            {
                continue;
            }

            for (int k = 1; k <= tail.Count; k++)
            {
                int from = tail[^k];
                string letters = new([.. tail[^k..].Select(t => lines[i][t])]);
                if (context.NameForms.Contains(Fold(letters + headLetters).Text))
                {
                    lines[i] = lines[i][..from] + NameMarker;
                    int headStart = lines[i + 1].Length - lines[i + 1].TrimStart().Length;
                    lines[i + 1] = lines[i + 1][..headStart] + NameMarker + lines[i + 1][headEnd..];
                    break;
                }
            }
        }
    }

    /// <summary>The positions of the single letters, one space apart, ending a line (at most <see cref="MaxSpacedLetters"/>).</summary>
    private static List<int> SpacedLettersAtEnd(string line)
    {
        var positions = new List<int>();
        int p = line.TrimEnd().Length - 1;
        while (p >= 0 && positions.Count < MaxSpacedLetters && char.IsLetter(line[p]) && (p == 0 || line[p - 1] == ' '))
        {
            positions.Insert(0, p);
            if (p < 2 || line[p - 1] != ' ' || !char.IsLetter(line[p - 2]) || (p >= 3 && line[p - 3] != ' '))
            {
                break;
            }

            p -= 2;
        }

        return positions;
    }

    /// <summary>The single letters, one space apart, starting a line, and where they end (at most <see cref="MaxSpacedLetters"/>).</summary>
    private static (int End, string Letters) SpacedLettersAtStart(string line)
    {
        var letters = new StringBuilder();
        int p = line.Length - line.TrimStart().Length;
        int end = p;
        while (p < line.Length && letters.Length < MaxSpacedLetters && char.IsLetter(line[p]) && (p + 1 == line.Length || !char.IsLetterOrDigit(line[p + 1])))
        {
            letters.Append(line[p]);
            end = p + 1;
            if (p + 2 >= line.Length || line[p + 1] != ' ' || !char.IsLetter(line[p + 2]))
            {
                break;
            }

            p += 2;
        }

        return (end, letters.ToString());
    }

    [GeneratedRegex(@"(?<![\p{L}\p{N}])\p{L}(?: \p{L}){2,}(?![\p{L}\p{N}])", Options, MatchTimeoutMilliseconds)]
    private static partial Regex LetterSpacedPattern();

    /// <summary>A maiden name after its trigger, the trigger a whole word (review M-2: <i>need</i>, <i>Needham</i> are not <i>née</i>).</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:nee|kizlik soyadi|maiden name)(?![\p{L}\p{N}])\s*[:：]?\s*(?<name>\p{L}+)", Options, MatchTimeoutMilliseconds)]
    private static partial Regex MaidenNamePattern();

    [GeneratedRegex(@"(?<=\[name\][ \t]{1,3})\p{Lu}\.?(?=[ \t]{1,3}\[name\])", Options, MatchTimeoutMilliseconds)]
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
