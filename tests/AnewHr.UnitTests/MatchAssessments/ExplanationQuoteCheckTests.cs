using System.Text;
using AnewHr.Application.Features.MatchAssessments;
using Shouldly;

namespace AnewHr.UnitTests.MatchAssessments;

/// <summary>
/// Spec 0016, AC-7 (triage round 1b, M-2-R): an explanation must not carry the masked CV's words past the row's accepted
/// passages. The rule: any run of five consecutive words of the explanation that also stands in the masked CV text must
/// stand inside one of the row's accepted passages; compared as passages are (NFC, white space ignored between words),
/// without letter case, Turkish dotted and dotless i folded together. A word is a run of letters and digits.
/// </summary>
public sealed class ExplanationQuoteCheckTests
{
    private const string Page1 = "[NAME]\nSenior backend developer\n\nRan nightly batch loads into PostgreSQL and tuned the slowest queries.\nLed a team of four engineers.";
    private const string Page2 = "Basic Docker knowledge.\nİstanbul Teknik Üniversitesi, Bilgisayar Mühendisliği bölümünden ılık bir derece ile mezun oldu.";

    private static readonly ExplanationQuoteCheck Cv = ExplanationQuoteCheck.Of([Page1, Page2]);

    [Fact]
    public void AC7_a_five_word_run_of_the_CV_outside_every_accepted_passage_is_a_quote()
    {
        Cv.QuotesOutside("Loads into PostgreSQL and tuned the slowest queries of the warehouse.", []).ShouldBeTrue();
    }

    [Fact]
    public void AC7_the_same_run_inside_an_accepted_passage_of_the_row_is_not_a_quote()
    {
        Cv.QuotesOutside("Loads into PostgreSQL and tuned the slowest queries of the warehouse.", ["Ran nightly batch loads into PostgreSQL and tuned the slowest queries."])
            .ShouldBeFalse();
    }

    [Fact]
    public void AC7_a_run_inside_a_passage_of_another_row_or_of_none_is_still_a_quote()
    {
        Cv.QuotesOutside("Into PostgreSQL and tuned the slowest queries.", ["Led a team of four engineers."]).ShouldBeTrue();
    }

    [Theory]
    [InlineData("They tuned the slowest ones, by the look of it.")] // "tuned the slowest" — three words
    [InlineData("Says: and tuned the slowest — no more.")] // "and tuned the slowest" — four words
    [InlineData("Led a team of five engineers.")] // "led a team of" — four, then a changed word
    [InlineData("The CV does not mention Kubernetes.")]
    public void AC7_an_overlap_of_four_words_or_fewer_is_not_a_quote(string explanation)
    {
        Cv.QuotesOutside(explanation, []).ShouldBeFalse(explanation);
    }

    [Theory]
    [InlineData("The candidate AND TUNED THE SLOWEST QUERIES.")] // letter case
    [InlineData("tuned   the\nslowest\t\tqueries.\r\nLed a")] // white space and line breaks
    [InlineData("tuned the slowest queries led a team")] // across a sentence end and a line break of the CV
    [InlineData("“and, tuned the slowest… queries” — so it says")] // punctuation between the words
    public void AC7_white_space_case_and_punctuation_variants_of_a_run_are_caught(string explanation)
    {
        Cv.QuotesOutside(explanation, []).ShouldBeTrue(explanation);
    }

    [Fact]
    public void AC7_a_decomposed_explanation_is_compared_with_the_composed_CV_text()
    {
        string decomposed = "Bilgisayar Mühendisliği bölümünden ılık bir derece".Normalize(NormalizationForm.FormD);

        Cv.QuotesOutside(decomposed, []).ShouldBeTrue();
    }

    [Theory]
    [InlineData("ISTANBUL TEKNIK ÜNIVERSITESI BILGISAYAR MÜHENDISLIĞI")] // dotless capital I for İ and i
    [InlineData("istanbul teknik üniversitesi bilgisayar mühendisliği")] // lower case dotted i for İ
    [InlineData("İSTANBUL TEKNİK ÜNİVERSİTESİ BİLGİSAYAR MÜHENDİSLİĞİ")] // Turkish upper case, dotted capital İ
    [InlineData("bölümünden ILIK BİR DERECE İLE")] // capital I for the dotless ı of "ılık"
    [InlineData("bölümünden iliK bir derece ile")] // dotted i for the dotless ı
    public void AC7_Turkish_dotted_and_dotless_i_in_any_case_are_caught(string explanation)
    {
        Cv.QuotesOutside(explanation, []).ShouldBeTrue(explanation);
    }

    [Fact]
    public void AC7_a_Turkish_run_inside_an_accepted_passage_is_not_a_quote_whatever_its_case()
    {
        Cv.QuotesOutside("İSTANBUL TEKNİK ÜNİVERSİTESİ, BİLGİSAYAR MÜHENDİSLİĞİ bölümü.", ["İstanbul Teknik Üniversitesi, Bilgisayar Mühendisliği"]).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Ran nightly batch loads into", "ran|nightly|batch|loads|into")]
    [InlineData("C#, .NET 8 and ASP.NET", "c|net|8|and|asp|net")]
    [InlineData("İzmir'de IŞIK ılık", "izmir|de|isik|ilik")] // diacritics dropped, as masking's fold drops them
    [InlineData("ﬁnance Ｋａｆｋａ", "finance|kafka")] // ligature and full-width letters unfolded
    [InlineData("docu­ment migra‍tion zero​width", "document|migration|zerowidth")] // format characters inside a word dropped
    [InlineData("", "")]
    public void AC7_words_are_runs_of_letters_and_digits_folded_without_case(string text, string words)
    {
        string.Join('|', ExplanationQuoteCheck.Words(text)).ShouldBe(words);
    }

    /// <summary>Masking's compatibility forms (fix round 3, L-1): ligatures, full-width letters, format characters inside words.</summary>
    private const string FoldPage = "Deﬁned the ﬁnancial reporting workﬂow for the payments team.\n"
        + "Operated Ｋａｆｋａ clusters for the billing team.\n"
        + "Wrote docu­mentation for the internal billing service.\n"
        + "Led migra‍tion of the reporting stack to the cloud.";

    private static readonly ExplanationQuoteCheck FoldCv = ExplanationQuoteCheck.Of([FoldPage]);

    [Theory]
    [InlineData("Defined the financial reporting workflow.")] // "ﬁ" / "ﬂ" ligatures in the CV, plain letters here
    [InlineData("Operated Kafka clusters for the billing.")] // a full-width word in the CV (every window holds it)
    [InlineData("Wrote documentation for the internal billing.")] // a soft hyphen inside a CV word
    [InlineData("Led migration of the reporting stack.")] // a zero-width joiner inside a CV word
    [InlineData("Wrote docu​men­tation for the internal billing.")] // format characters inside the explanation's word
    [InlineData("Ｏｐｅｒａｔｅｄ kafka clusters for the")] // a full-width word in the explanation
    public void AC7_words_are_compared_in_masking_s_compatibility_fold_with_format_characters_dropped_inside_a_word(string explanation)
    {
        FoldCv.QuotesOutside(explanation, []).ShouldBeTrue(explanation);
    }

    [Fact]
    public void AC7_line_end_hyphenation_is_not_joined_a_documented_residual()
    {
        ExplanationQuoteCheck cv = ExplanationQuoteCheck.Of(["Built and devel-\noped the nightly load jobs for finance."]);

        cv.QuotesOutside("Built and developed the nightly load jobs.", []).ShouldBeFalse("devel- / oped stays two words (docs/security.md, residual)");
    }

    [Fact]
    public void AC7_a_run_joining_the_end_of_one_page_and_the_start_of_the_next_is_a_quote()
    {
        // Page 1 ends "… Led a team of four engineers."; page 2 starts "Basic Docker knowledge." — the pages are read as one text.
        Cv.QuotesOutside("Of four engineers; basic Docker skills too.", []).ShouldBeTrue();
    }

    [Fact]
    public void AC7_a_window_spanning_two_adjacent_accepted_passages_is_a_quote_the_conservative_outcome()
    {
        string[] adjacent = ["Ran nightly batch loads into PostgreSQL and tuned the slowest queries.", "Led a team of four engineers."];

        Cv.QuotesOutside("Ran nightly batch loads into PostgreSQL. Led a team of four engineers.", adjacent).ShouldBeFalse("each run stands inside one passage");
        Cv.QuotesOutside("Tuned the slowest queries, led a team.", adjacent).ShouldBeTrue("the window stands inside neither passage, so the engine is asked again");
    }

    [Fact]
    public void AC7_an_explanation_shorter_than_five_words_never_quotes()
    {
        Cv.QuotesOutside("Ran nightly batch loads", []).ShouldBeFalse();
    }

    [Fact]
    public void AC7_a_CV_of_100000_characters_and_a_500_character_explanation_are_checked_in_linear_time()
    {
        var page = new StringBuilder();
        for (int i = 0; page.Length < 100_000; i++)
        {
            page.Append("word").Append(i).Append(' ');
        }

        string explanation = string.Join(' ', Enumerable.Range(5_000, 100).Select(i => "word" + i))[..500];
        var timer = System.Diagnostics.Stopwatch.StartNew();
        ExplanationQuoteCheck check = ExplanationQuoteCheck.Of([page.ToString()]);

        bool quotes = check.QuotesOutside(explanation, []);

        timer.Stop();
        quotes.ShouldBeTrue("word5000 … word5004 stand in the CV");
        timer.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    // Fix round 4 (review round 3, L-1; R-06): an invisible character is ambiguous — a joiner inside a word or a
    // separator between words — so the check compares under every reading and neither meaning lets a quote escape.

    /// <summary>Every kind of default-ignorable code point the check must treat as ambiguous (Cf and the others), by escape.</summary>
    private static readonly string[] Invisible =
    [
        "\u00AD", "\u034F", "\u061C", "\u115F", "\u1160", "\u17B4", "\u17B5", "\u180B", "\u180C", "\u180D", "\u180E", "\u180F",
        "\u200B", "\u200C", "\u200D", "\u200E", "\u200F", "\u202A", "\u202B", "\u202C", "\u202D", "\u202E",
        "\u2060", "\u2061", "\u2062", "\u2063", "\u2064", "\u2066", "\u2067", "\u2068", "\u2069", "\u206A", "\u206F",
        "\u3164", "\uFE00", "\uFE0F", "\uFEFF", "\uFFA0", "\uFFF9", "\uFFFA", "\uFFFB",
        "\U000E0001", "\U000E0020", "\U000E007F", "\U000E0100", "\U0001BCA0", "\U0001D173",
    ];

    /// <summary>Space-like characters: they separate words in every reading.</summary>
    private static readonly string[] Spaces =
    [
        " ", "\t", "\n", "\r\n", "\u00A0", "\u1680", "\u2000", "\u2002", "\u2007", "\u2009", "\u200A", "\u2028", "\u2029", "\u202F", "\u205F", "\u3000",
    ];

    public static TheoryData<string> InvisibleCharacters() => [.. Invisible.Select(c => char.ConvertToUtf32(c, 0).ToString("X4", System.Globalization.CultureInfo.InvariantCulture))];

    private static string FromHex(string hex) => char.ConvertFromUtf32(Convert.ToInt32(hex, 16));

    [Fact]
    public void AC7_a_zero_width_space_between_the_explanation_s_words_does_not_join_them()
    {
        Cv.QuotesOutside("They write: tuned\u200Bthe\u200Bslowest\u200Bqueries\u200Bled\u200Ba team.", []).ShouldBeTrue();
    }

    [Fact]
    public void AC7_a_zero_width_space_between_the_CV_s_words_does_not_join_them()
    {
        ExplanationQuoteCheck cv = ExplanationQuoteCheck.Of(["Tuned\u200Bthe\u200Bslowest\u200Bqueries\u200Bfor\u200Bthe reports team."]);

        cv.QuotesOutside("Says they tuned the slowest queries for the team.", []).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(InvisibleCharacters))]
    public void AC7_an_invisible_character_between_every_word_of_a_run_is_caught(string hex)
    {
        string c = FromHex(hex);

        Cv.QuotesOutside(string.Join(c, "and tuned the slowest queries".Split(' ')), []).ShouldBeTrue(hex);
        Cv.QuotesOutside(string.Join(c + " ", "and tuned the slowest queries".Split(' ')), []).ShouldBeTrue(hex + " before a space");
    }

    [Theory]
    [MemberData(nameof(InvisibleCharacters))]
    public void AC7_an_invisible_character_inside_every_word_of_a_run_is_caught(string hex)
    {
        string c = FromHex(hex);
        string run = string.Join(' ', "and tuned the slowest queries".Split(' ').Select(w => w[..1] + c + w[1..]));

        Cv.QuotesOutside(run, []).ShouldBeTrue(hex);
    }

    [Fact]
    public void AC7_an_explanation_mixing_joiners_inside_words_and_separators_between_them_is_caught()
    {
        // Every window holds both kinds: neither "all joined" nor "all split" reads the CV's words.
        Cv.QuotesOutside("tu\u00ADned\u200Bthe slo\u200Dwest\u2060queries le\u00ADd", []).ShouldBeTrue();
    }

    [Fact]
    public void AC7_an_invisible_character_in_a_word_of_the_CV_still_matches_the_plain_word()
    {
        ExplanationQuoteCheck cv = ExplanationQuoteCheck.Of(["Wrote the docu\u00ADmen\u200Btation of the billing service."]);

        cv.QuotesOutside("Wrote the documentation of the billing.", []).ShouldBeTrue();
    }

    [Fact]
    public void AC7_property_random_invisible_characters_and_spaces_never_hide_a_quoted_run_seeded()
    {
        string[] runs =
        [
            "Ran nightly batch loads into PostgreSQL and tuned the slowest queries.",
            "Led a team of four engineers. Basic Docker knowledge.",
            "İstanbul Teknik Üniversitesi, Bilgisayar Mühendisliği bölümünden ılık bir derece",
        ];
        var random = new Random(160_004);
        for (int trial = 0; trial < 2_000; trial++)
        {
            string disguised = Disguise(runs[random.Next(runs.Length)], random);

            Cv.QuotesOutside(disguised, []).ShouldBeTrue($"trial {trial}: {Escaped(disguised)}");
        }
    }

    [Fact]
    public void AC7_property_random_invisible_characters_in_an_echo_of_the_row_s_own_passage_never_flag_it_seeded()
    {
        const string passage = "Ran nightly batch loads into PostgreSQL and tuned the slowest queries.";
        var random = new Random(160_005);
        for (int trial = 0; trial < 2_000; trial++)
        {
            string disguised = Disguise(passage, random);

            Cv.QuotesOutside(disguised, [passage]).ShouldBeFalse($"trial {trial}: {Escaped(disguised)}");
        }
    }

    /// <summary>
    /// One to twelve insertions at random positions: an invisible character anywhere (inside a word or between words), or
    /// a space-like character next to an existing gap (a space inside a word changes the words in every reading).
    /// </summary>
    private static string Disguise(string run, Random random)
    {
        var text = new StringBuilder(run);
        int insertions = random.Next(1, 13);
        for (int i = 0; i < insertions; i++)
        {
            if (random.Next(4) == 0)
            {
                int[] gaps = [.. Enumerable.Range(0, text.Length).Where(p => text[p] == ' ')];
                text.Insert(gaps[random.Next(gaps.Length)], Spaces[random.Next(Spaces.Length)]);
            }
            else
            {
                int position;
                do
                {
                    position = random.Next(text.Length + 1);
                }
                while (position > 0 && position < text.Length && char.IsLowSurrogate(text[position]));

                text.Insert(position, Invisible[random.Next(Invisible.Length)]);
            }
        }

        return text.ToString();
    }

    private static string Escaped(string text) =>
        string.Concat(text.EnumerateRunes().Select(r => r.Value is >= 0x20 and < 0x7F ? r.ToString() : $"<U+{r.Value:X4}>"));
}
