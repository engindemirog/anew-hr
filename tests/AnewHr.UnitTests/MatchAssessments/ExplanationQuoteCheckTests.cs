using System.Text;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.UnitTests.Support;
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
        Cv.Check("Loads into PostgreSQL and tuned the slowest queries of the warehouse.", []).ShouldBe(ExplanationFault.Quote);
    }

    [Fact]
    public void AC7_the_same_run_inside_an_accepted_passage_of_the_row_is_not_a_quote()
    {
        Cv.Check("Loads into PostgreSQL and tuned the slowest queries of the warehouse.", ["Ran nightly batch loads into PostgreSQL and tuned the slowest queries."])
            .ShouldBe(ExplanationFault.None);
    }

    [Fact]
    public void AC7_a_run_inside_a_passage_of_another_row_or_of_none_is_still_a_quote()
    {
        Cv.Check("Into PostgreSQL and tuned the slowest queries.", ["Led a team of four engineers."]).ShouldBe(ExplanationFault.Quote);
    }

    [Theory]
    [InlineData("They tuned the slowest ones, by the look of it.")] // "tuned the slowest" — three words
    [InlineData("Says: and tuned the slowest — no more.")] // "and tuned the slowest" — four words
    [InlineData("Led a team of five engineers.")] // "led a team of" — four, then a changed word
    [InlineData("The CV does not mention Kubernetes.")]
    public void AC7_an_overlap_of_four_words_or_fewer_is_not_a_quote(string explanation)
    {
        Cv.Check(explanation, []).ShouldBe(ExplanationFault.None, explanation);
    }

    [Theory]
    [InlineData("The candidate AND TUNED THE SLOWEST QUERIES.")] // letter case
    [InlineData("tuned   the\nslowest\t\tqueries.\r\nLed a")] // white space and line breaks
    [InlineData("tuned the slowest queries led a team")] // across a sentence end and a line break of the CV
    [InlineData("“and, tuned the slowest… queries” — so it says")] // punctuation between the words
    public void AC7_white_space_case_and_punctuation_variants_of_a_run_are_caught(string explanation)
    {
        Cv.Check(explanation, []).ShouldBe(ExplanationFault.Quote, explanation);
    }

    [Fact]
    public void AC7_a_decomposed_explanation_is_compared_with_the_composed_CV_text()
    {
        string decomposed = "Bilgisayar Mühendisliği bölümünden ılık bir derece".Normalize(NormalizationForm.FormD);

        Cv.Check(decomposed, []).ShouldBe(ExplanationFault.Quote);
    }

    [Theory]
    [InlineData("ISTANBUL TEKNIK ÜNIVERSITESI BILGISAYAR MÜHENDISLIĞI")] // dotless capital I for İ and i
    [InlineData("istanbul teknik üniversitesi bilgisayar mühendisliği")] // lower case dotted i for İ
    [InlineData("İSTANBUL TEKNİK ÜNİVERSİTESİ BİLGİSAYAR MÜHENDİSLİĞİ")] // Turkish upper case, dotted capital İ
    [InlineData("bölümünden ILIK BİR DERECE İLE")] // capital I for the dotless ı of "ılık"
    [InlineData("bölümünden iliK bir derece ile")] // dotted i for the dotless ı
    public void AC7_Turkish_dotted_and_dotless_i_in_any_case_are_caught(string explanation)
    {
        Cv.Check(explanation, []).ShouldBe(ExplanationFault.Quote, explanation);
    }

    [Fact]
    public void AC7_a_Turkish_run_inside_an_accepted_passage_is_not_a_quote_whatever_its_case()
    {
        Cv.Check("İSTANBUL TEKNİK ÜNİVERSİTESİ, BİLGİSAYAR MÜHENDİSLİĞİ bölümü.", ["İstanbul Teknik Üniversitesi, Bilgisayar Mühendisliği"]).ShouldBe(ExplanationFault.None);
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
    [InlineData("Ｏｐｅｒａｔｅｄ kafka clusters for the")] // a full-width word in the explanation
    public void AC7_words_are_compared_in_masking_s_compatibility_fold_with_format_characters_dropped_inside_a_CV_word(string explanation)
    {
        FoldCv.Check(explanation, []).ShouldBe(ExplanationFault.Quote, explanation);
    }

    [Fact]
    public void AC7_format_characters_inside_the_explanation_s_word_are_refused_before_any_search()
    {
        // Fix round 5 (R-06 redesign): was "caught as a quote" (fix round 3); now refused as ambiguous — both reject.
        FoldCv.Check("Wrote docu\u200Bmen\u00ADtation for the internal billing.", []).ShouldBe(ExplanationFault.AmbiguousCharacter);
    }

    [Fact]
    public void AC7_line_end_hyphenation_is_not_joined_a_documented_residual()
    {
        ExplanationQuoteCheck cv = ExplanationQuoteCheck.Of(["Built and devel-\noped the nightly load jobs for finance."]);

        cv.Check("Built and developed the nightly load jobs.", []).ShouldBe(ExplanationFault.None, "devel- / oped stays two words (docs/security.md, residual)");
    }

    [Fact]
    public void AC7_a_run_joining_the_end_of_one_page_and_the_start_of_the_next_is_a_quote()
    {
        // Page 1 ends "… Led a team of four engineers."; page 2 starts "Basic Docker knowledge." — the pages are read as one text.
        Cv.Check("Of four engineers; basic Docker skills too.", []).ShouldBe(ExplanationFault.Quote);
    }

    [Fact]
    public void AC7_a_window_spanning_two_adjacent_accepted_passages_is_a_quote_the_conservative_outcome()
    {
        string[] adjacent = ["Ran nightly batch loads into PostgreSQL and tuned the slowest queries.", "Led a team of four engineers."];

        Cv.Check("Ran nightly batch loads into PostgreSQL. Led a team of four engineers.", adjacent).ShouldBe(ExplanationFault.None, "each run stands inside one passage");
        Cv.Check("Tuned the slowest queries, led a team.", adjacent).ShouldBe(ExplanationFault.Quote, "the window stands inside neither passage, so the engine is asked again");
    }

    [Fact]
    public void AC7_an_explanation_shorter_than_five_words_never_quotes()
    {
        Cv.Check("Ran nightly batch loads", []).ShouldBe(ExplanationFault.None);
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

        ExplanationFault fault = check.Check(explanation, []);

        timer.Stop();
        fault.ShouldBe(ExplanationFault.Quote, "word5000 … word5004 stand in the CV");
        timer.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    // Fix round 4 (review round 3, L-1) searched every reading of an invisible character in the explanation; fix round 5
    // (review round 4, M-1; R-06 redesign) refuses the ambiguity instead: an explanation holding any invisible character
    // is not a valid answer, so it has one reading and the check is one linear pass. Cases that fix round 4 expected to be
    // "caught as a quote" now expect AmbiguousCharacter — both reject (recorded in the plan, Fix round 5).

    /// <summary>Every kind of default-ignorable code point the check must treat as ambiguous (Cf and the others), by escape.</summary>
    private static readonly string[] Invisible =
    [
        "\u00AD", "\u034F", "\u061C", "\u115F", "\u1160", "\u17B4", "\u17B5", "\u180B", "\u180C", "\u180D", "\u180E", "\u180F",
        "\u200B", "\u200C", "\u200D", "\u200E", "\u200F", "\u202A", "\u202B", "\u202C", "\u202D", "\u202E",
        "\u2060", "\u2061", "\u2062", "\u2063", "\u2064", "\u2066", "\u2067", "\u2068", "\u2069", "\u206A", "\u206F",
        "\u3164", "\uFE00", "\uFE0F", "\uFEFF", "\uFFA0", "\uFFF9", "\uFFFA", "\uFFFB",
        "\U000E0001", "\U000E0020", "\U000E007F", "\U000E0100", "\U000E0101", "\U0001BCA0", "\U0001D173",
    ];

    /// <summary>Space-like characters: they separate words and are plain text.</summary>
    private static readonly string[] Spaces =
    [
        " ", "\t", "\n", "\r\n", "\u00A0", "\u1680", "\u2000", "\u2002", "\u2007", "\u2009", "\u200A", "\u2028", "\u2029", "\u202F", "\u205F", "\u3000",
    ];

    public static TheoryData<string> InvisibleCharacters() => [.. Invisible.Select(c => char.ConvertToUtf32(c, 0).ToString("X4", System.Globalization.CultureInfo.InvariantCulture))];

    /// <summary>The sample review round 4 asked for, across the set: Cf, the combining grapheme joiner, a BMP and a supplementary variation selector, a Hangul filler.</summary>
    public static TheoryData<string> SampledAmbiguousCharacters() => ["00AD", "200B", "200C", "200D", "2060", "FEFF", "180E", "034F", "FE0F", "E0101", "3164"];

    private static string FromHex(string hex) => char.ConvertFromUtf32(Convert.ToInt32(hex, 16));

    private const string Plain = "The CV does not mention Kubernetes.";

    [Theory]
    [MemberData(nameof(SampledAmbiguousCharacters))]
    public void AC7_an_explanation_holding_an_ambiguous_character_anywhere_is_invalid_even_when_it_quotes_nothing(string hex)
    {
        string c = FromHex(hex);

        Cv.Check(Plain.Replace(" not ", " not" + c + " ", StringComparison.Ordinal), []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex + " between words");
        Cv.Check(Plain.Replace("mention", "men" + c + "tion", StringComparison.Ordinal), []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex + " inside a word");
        Cv.Check(c + Plain, []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex + " at the start");
        Cv.Check(Plain + c, []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex + " at the end");
    }

    [Fact]
    public void AC7_a_plain_explanation_is_valid()
    {
        Cv.Check(Plain, []).ShouldBe(ExplanationFault.None);
        Cv.Check("Altı yıl C# deneyimi belirtilmiş; Kubernetes'ten söz edilmiyor.", []).ShouldBe(ExplanationFault.None);
    }

    [Fact]
    public void AC7_an_explanation_with_an_unpaired_surrogate_is_invalid()
    {
        Cv.Check("The CV does not \uD800mention Kubernetes.", []).ShouldBe(ExplanationFault.AmbiguousCharacter);
        Cv.Check("The CV does not mention Kubernetes.\uDC00", []).ShouldBe(ExplanationFault.AmbiguousCharacter);
    }

    [Fact]
    public void AC7_an_explanation_holding_an_ambiguous_character_is_refused_even_inside_its_own_accepted_passage()
    {
        // Changed expectation (R-06 redesign): fix round 4 found no quote here; the character makes it invalid now.
        const string passage = "Ran nightly batch loads into PostgreSQL and tuned the slowest queries.";

        Cv.Check("Ran nightly batch loads into Postgre\u00ADSQL.", [passage]).ShouldBe(ExplanationFault.AmbiguousCharacter);
    }

    [Fact]
    public void AC7_a_zero_width_space_between_the_explanation_s_words_is_refused()
    {
        // Changed expectation: was Quote (fix round 4).
        Cv.Check("They write: tuned\u200Bthe\u200Bslowest\u200Bqueries\u200Bled\u200Ba team.", []).ShouldBe(ExplanationFault.AmbiguousCharacter);
    }

    [Fact]
    public void AC7_a_zero_width_space_between_the_CV_s_words_does_not_join_them()
    {
        ExplanationQuoteCheck cv = ExplanationQuoteCheck.Of(["Tuned\u200Bthe\u200Bslowest\u200Bqueries\u200Bfor\u200Bthe reports team."]);

        cv.Check("Says they tuned the slowest queries for the team.", []).ShouldBe(ExplanationFault.Quote);
    }

    [Theory]
    [MemberData(nameof(InvisibleCharacters))]
    public void AC7_an_invisible_character_between_every_word_of_a_run_is_refused(string hex)
    {
        // Changed expectation: was Quote (fix round 4).
        string c = FromHex(hex);

        Cv.Check(string.Join(c, "and tuned the slowest queries".Split(' ')), []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex);
        Cv.Check(string.Join(c + " ", "and tuned the slowest queries".Split(' ')), []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex + " before a space");
    }

    [Theory]
    [MemberData(nameof(InvisibleCharacters))]
    public void AC7_an_invisible_character_inside_every_word_of_a_run_is_refused(string hex)
    {
        // Changed expectation: was Quote (fix round 4).
        string c = FromHex(hex);
        string run = string.Join(' ', "and tuned the slowest queries".Split(' ').Select(w => w[..1] + c + w[1..]));

        Cv.Check(run, []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex);
    }

    [Fact]
    public void AC7_an_explanation_mixing_joiners_inside_words_and_separators_between_them_is_refused()
    {
        // Changed expectation: was Quote (fix round 4).
        Cv.Check("tu\u00ADned\u200Bthe slo\u200Dwest\u2060queries le\u00ADd", []).ShouldBe(ExplanationFault.AmbiguousCharacter);
    }

    [Theory]
    [MemberData(nameof(InvisibleCharacters))]
    public void AC7_an_invisible_character_in_a_word_of_the_CV_still_matches_the_plain_word(string hex)
    {
        string c = FromHex(hex);
        ExplanationQuoteCheck cv = ExplanationQuoteCheck.Of(["Wrote the docu" + c + "mentation of the billing service."]);
        ExplanationQuoteCheck between = ExplanationQuoteCheck.Of(["Wrote" + c + "the" + c + "documentation" + c + "of" + c + "the billing service."]);

        cv.Check("Wrote the documentation of the billing.", []).ShouldBe(ExplanationFault.Quote, hex + " inside a CV word");
        between.Check("Wrote the documentation of the billing.", []).ShouldBe(ExplanationFault.Quote, hex + " between CV words");
    }

    [Fact]
    public void AC7_mixed_invisible_characters_in_a_word_of_the_CV_still_match_the_plain_word()
    {
        ExplanationQuoteCheck cv = ExplanationQuoteCheck.Of(["Wrote the docu\u00ADmen\u200Btation of the billing service."]);

        cv.Check("Wrote the documentation of the billing.", []).ShouldBe(ExplanationFault.Quote);
    }

    [Fact]
    public void AC7_property_random_invisible_characters_and_spaces_never_let_a_quoted_run_through_seeded()
    {
        // Changed expectation: fix round 4 expected Quote for every trial; now a trial with an invisible character is
        // AmbiguousCharacter and one with spaces only is Quote — every trial is refused either way.
        string[] runs =
        [
            "Ran nightly batch loads into PostgreSQL and tuned the slowest queries.",
            "Led a team of four engineers. Basic Docker knowledge.",
            "İstanbul Teknik Üniversitesi, Bilgisayar Mühendisliği bölümünden ılık bir derece",
        ];
        var random = new Random(160_004);
        for (int trial = 0; trial < 2_000; trial++)
        {
            (string disguised, bool invisible) = Disguise(runs[random.Next(runs.Length)], random, allowInvisible: true);

            Cv.Check(disguised, []).ShouldBe(invisible ? ExplanationFault.AmbiguousCharacter : ExplanationFault.Quote, $"trial {trial}: {Escaped(disguised)}");
        }
    }

    [Fact]
    public void AC7_property_a_plain_echo_of_the_row_s_own_passage_is_never_flagged_seeded()
    {
        const string passage = "Ran nightly batch loads into PostgreSQL and tuned the slowest queries.";
        var random = new Random(160_005);
        for (int trial = 0; trial < 2_000; trial++)
        {
            (string echo, _) = Disguise(passage, random, allowInvisible: false);

            Cv.Check(echo, [passage]).ShouldBe(ExplanationFault.None, $"trial {trial}: {Escaped(echo)}");
        }
    }

    /// <summary>
    /// One to twelve insertions at random positions: an invisible character anywhere (inside a word or between words), or
    /// a space-like character next to an existing gap (a space inside a word changes the words in every reading).
    /// </summary>
    private static (string Text, bool Invisible) Disguise(string run, Random random, bool allowInvisible)
    {
        var text = new StringBuilder(run);
        bool invisible = false;
        int insertions = random.Next(1, 13);
        for (int i = 0; i < insertions; i++)
        {
            if (!allowInvisible || random.Next(4) == 0)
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
                invisible = true;
            }
        }

        return (text.ToString(), invisible);
    }

    private static string Escaped(string text) =>
        string.Concat(text.EnumerateRunes().Select(r => r.Value is >= 0x20 and < 0x7F ? r.ToString() : $"<U+{r.Value:X4}>"));

    // Review round 4, M-1: the adversarial input — a CV of about 99,000 characters of runs of "a", each of a seeded random
    // length 1 to 10 (so nearly every four-word prefix of such runs stands in the CV), plus one 250-letter word (so no
    // word length cuts a join short). Against it, fix round 4's every-reading search of 250 letters joined by U+200B
    // explored every split of the explanation. Each check must now finish inside the bound, whatever the explanation.

    /// <summary>The bound for one explanation's check against an indexed CV (review round 4, M-1): 200 ms.</summary>
    private static readonly TimeSpan CheckBound = TimeSpan.FromMilliseconds(200);

    private static readonly Lazy<(ExplanationQuoteCheck Cv, string Opening)> Adversarial = new(() =>
    {
        var random = new Random(160_016);
        var page = new StringBuilder();
        List<int> lengths = [];
        while (page.Length < 99_000)
        {
            // Never five one-letter runs in a row, so the plain "a a a a a" is not a window of the CV.
            int length = lengths.Count >= 4 && lengths[^4..].All(l => l == 1) ? 2 : random.Next(1, 11);
            lengths.Add(length);
            page.Append('a', length).Append(' ');
        }

        page.Append('a', 250);
        string opening = string.Join(' ', lengths.Take(5).Select(l => new string('a', l))); // the CV's first five runs: a plain quote
        return (ExplanationQuoteCheck.Of([page.ToString()]), opening);
    });

    public static TheoryData<string> AdversarialExplanations() => ["joined by U+200B", "plain, 250 one-letter words", "plain, the CV's opening"];

    [Theory]
    [MemberData(nameof(AdversarialExplanations))]
    public void AC7_the_adversarial_input_of_review_round_4_is_checked_within_the_bound(string variant)
    {
        (ExplanationQuoteCheck cv, string opening) = Adversarial.Value;
        (string explanation, ExplanationFault expected) = variant switch
        {
            "joined by U+200B" => (string.Join('\u200B', Enumerable.Repeat("a", 250)), ExplanationFault.AmbiguousCharacter), // 499 code points, refused
            "plain, 250 one-letter words" => (string.Join(' ', Enumerable.Repeat("a", 250)), ExplanationFault.None),
            _ => (opening, ExplanationFault.Quote),
        };
        cv.Check("Warm up the code path once.", []);

        ExplanationFault fault = cv.Check(explanation, []);
        TimeSpan fastest = Timing.Fastest(() => cv.Check(explanation, []));

        (fault, fastest < CheckBound).ShouldBe((expected, true), $"{variant}: fastest of {Timing.Runs} runs {fastest.TotalMilliseconds:F1} ms");
    }
}

// Review round 5 (fix round 6). The class runs alone: its timing case compares milliseconds, which other tests of the
// assembly running beside it would distort (found with B-144).
[Collection(QuoteCheckTimingCollection.Name)]
public sealed class ExplanationQuoteCheckRound5Tests
{
    private static readonly ExplanationQuoteCheck Cv = ExplanationQuoteCheck.Of(["Ran nightly batch loads into PostgreSQL and tuned the slowest queries."]);

    private const string Plain = "The CV does not mention Kubernetes.";

    // L-1: a CV word cut by many invisible characters is joined back in one pass, not by repeated string concatenation.
    // The bound is the scaling: eight times the pieces take about eight times as long joined in one pass, about 64
    // times by repeated concatenation (fix round 6 measured 420–605 ms against 28–32 ms at 50,000 pieces). The absolute
    // ceiling only guards against a hang. A check done in under 175 ms at 50,000 pieces is not judged by its ratio (found
    // with B-144): the one-pass join takes 24–29 ms there, and under the parallel test load it measured 3.5 ms at 6,250
    // and 96.5–97.5 ms at 50,000 (×25–27), past the bound; the repeated concatenation put back measured 326–413 ms.
    private static readonly TimeSpan LinearFloor = TimeSpan.FromMilliseconds(175);

    [Fact]
    public void AC7_L1_a_CV_word_cut_by_50000_invisible_characters_is_indexed_and_checked_within_the_bound()
    {
        static ExplanationFault IndexAndCheck(string page) => ExplanationQuoteCheck.Of([page]).Check("a a a a a", []);
        string large = string.Concat(Enumerable.Repeat("a­", 50_000)); // 100,000 characters, 50,000 pieces
        string small = string.Concat(Enumerable.Repeat("a­", 6_250));

        (IndexAndCheck(small), IndexAndCheck(large)).ShouldBe((ExplanationFault.Quote, ExplanationFault.Quote));
        (TimeSpan smallTime, TimeSpan largeTime) = Timing.FastestInTurn(() => IndexAndCheck(small), () => IndexAndCheck(large));

        double ratio = largeTime / smallTime;
        string measured = $"6,250 pieces {smallTime.TotalMilliseconds:F1} ms, 50,000 pieces {largeTime.TotalMilliseconds:F1} ms, ×{ratio:F1}";
        largeTime.ShouldBeLessThan(TimeSpan.FromSeconds(5), measured);
        if (largeTime >= LinearFloor)
        {
            ratio.ShouldBeLessThan(24, measured);
        }
    }

    [Fact]
    public void AC7_L1_the_joined_reading_of_a_word_cut_by_invisible_characters_is_one_word()
    {
        ExplanationQuoteCheck.Words("do­cu​men⁠ta­tion of it").ShouldBe(["documentation", "of", "it"]);
        ExplanationQuoteCheck.Words(string.Concat(Enumerable.Repeat("a­", 1_000))).ShouldBe([new string('a', 1_000)]);
    }

    // Info-1: control characters other than tab, line feed and carriage return are refused like invisible characters.
    [Theory]
    [InlineData("0001")]
    [InlineData("0008")]
    [InlineData("007F")]
    [InlineData("0085")]
    [InlineData("009F")]
    public void AC7_Info1_an_explanation_holding_a_control_character_is_refused(string hex)
    {
        string c = char.ConvertFromUtf32(Convert.ToInt32(hex, 16));

        ExplanationQuoteCheck.HoldsAmbiguousCharacter(Plain + c).ShouldBeTrue(hex);
        Cv.Check(Plain.Replace(" not ", " not" + c + " ", StringComparison.Ordinal), []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex + " between words");
        Cv.Check(Plain.Replace("mention", "men" + c + "tion", StringComparison.Ordinal), []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex + " inside a word");
        Cv.Check(c + Plain, []).ShouldBe(ExplanationFault.AmbiguousCharacter, hex + " at the start");
    }

    [Theory]
    [InlineData("\t")]
    [InlineData("\n")]
    [InlineData("\r")]
    [InlineData("\r\n")]
    public void AC7_Info1_tab_line_feed_and_carriage_return_are_plain_text(string c)
    {
        Cv.Check("The CV" + c + "does not mention" + c + "Kubernetes.", []).ShouldBe(ExplanationFault.None);
        Cv.Check("tuned" + c + "the slowest" + c + "queries" + c + "of it", []).ShouldBe(ExplanationFault.None);
        Cv.Check("and" + c + "tuned the slowest" + c + "queries", []).ShouldBe(ExplanationFault.Quote);
    }
}

/// <summary>
/// The quote check's timing case runs after the parallel tests of the assembly, alone, so no other test of the assembly
/// competes with it for the processor while it measures (found with B-144).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class QuoteCheckTimingCollection
{
    public const string Name = "Quote check timing";
}
