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
    [InlineData("İzmir'de IŞIK ılık", "izmir|de|işik|ilik")]
    [InlineData("", "")]
    public void AC7_words_are_runs_of_letters_and_digits_folded_without_case(string text, string words)
    {
        string.Join('|', ExplanationQuoteCheck.Words(text)).ShouldBe(words);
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
}
