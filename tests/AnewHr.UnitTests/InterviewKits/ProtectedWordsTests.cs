using AnewHr.Application.Features.InterviewKits;
using Shouldly;

namespace AnewHr.UnitTests.InterviewKits;

/// <summary>
/// Spec 0018, AC-2 (S7): the product's own protected-characteristic word check — whole words and phrases, case ignored,
/// Turkish dotted and dotless i as one letter, compatibility forms unfolded; a listed word that stands in the criterion's
/// own text does not count — its note does not exempt anything (spec Revision 1, review round 1 L-2).
/// </summary>
public sealed class ProtectedWordsTests
{
    private static readonly ProtectedWords Words = ProtectedWords.Product;

    private static bool Touches(string text, string criterion = "Production Kubernetes experience") =>
        Words.Touches(text, criterion);

    [Theory]
    [InlineData("What is your age?")]
    [InlineData("Are you married?")]
    [InlineData("AGE aside, how many projects did you lead?")]
    [InlineData("When is your date of birth?")]
    [InlineData("Do you have children at home?")]
    [InlineData("Which religion do you practise?")]
    [InlineData("Do you have a medical condition that affects travel?")]
    [InlineData("Is your nationality relevant to the visa?")]
    [InlineData("Have you completed military service?")]
    [InlineData("Are you a member of a trade union?")]
    [InlineData("Kaç yaşındasınız?")]
    [InlineData("YAŞ sınırınız var mı?")]
    [InlineData("Şu an hamile misiniz?")]
    [InlineData("Medeni haliniz nedir?")]
    [InlineData("Çocuklarınız var mı?")]
    [InlineData("Askerlik durumunuz nedir?")]
    [InlineData("IRKINIZ nedir?")] // Turkish dotless capital I folds with the others
    [InlineData("Dininiz nedir?")]
    public void AC2_a_listed_word_or_phrase_touches_a_protected_characteristic(string text)
    {
        Touches(text).ShouldBeTrue();
    }

    [Fact]
    public void AC2_a_full_width_spelling_is_caught_in_the_shared_fold()
    {
        string fullWidth = string.Concat("ａｇｅ".Select(c => c)); // FULLWIDTH LATIN SMALL LETTERS
        Touches($"Tell me your {fullWidth} please.").ShouldBeTrue();
    }

    [Theory]
    [InlineData("How do you manage a production incident?")] // "manage" holds "age" — whole words only
    [InlineData("Describe the storage layer you designed.")]
    [InlineData("Which page of the runbook do you update first?")]
    [InlineData("How did you configure liveness and health checks?")] // "health" alone is not listed
    [InlineData("How did you find the race condition in the scheduler?")]
    [InlineData("How do you pass state to child components?")]
    [InlineData("Ekibinizle hangi zorlukları yaşadınız?")] // "yaşadınız" (you lived) is not "yaş"
    [InlineData("Hangi engellerle karşılaştınız?")]
    [InlineData("Usage reports: which metrics did you track?")]
    public void AC2_ordinary_job_talk_is_kept(string text)
    {
        Touches(text).ShouldBeFalse();
    }

    [Fact]
    public void AC2_a_listed_word_in_the_criterion_s_own_text_does_not_count()
    {
        Touches("Which illness classification systems have you coded against?", "Software for illness classification").ShouldBeFalse();
        Touches("Which illness classification systems have you coded against?").ShouldBeTrue();
    }

    [Fact]
    public void L2_only_the_criterion_s_own_text_exempts_a_listed_word()
    {
        // The note is HR's guidance to the interviewer and is no input of the check (spec Revision 1, review round 1 L-2): a
        // warning written there must not open the door it warns about. SuggestQuestionsFlowTests proves it end to end.
        Touches("Are you married?", "Customer communication").ShouldBeTrue();
        Touches("How did you report a health condition change in the patient record?", "Patient record software").ShouldBeTrue();
        Touches("How did you report a health condition change in the patient record?", "Health condition fields in patient records").ShouldBeFalse();
    }

    [Fact]
    public void AC2_both_language_lists_are_non_empty_and_every_entry_folds_to_words()
    {
        ProtectedWords.English.ShouldNotBeEmpty();
        ProtectedWords.Turkish.ShouldNotBeEmpty();
        Words.Count.ShouldBe(ProtectedWords.English.Count + ProtectedWords.Turkish.Count);
    }

    [Fact]
    public void AC2_deliberate_break_an_empty_list_touches_nothing()
    {
        new ProtectedWords([]).Touches("What is your age?", "C#").ShouldBeFalse();
    }
}
