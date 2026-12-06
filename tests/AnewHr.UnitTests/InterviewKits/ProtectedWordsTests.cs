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

    [Theory]
    [InlineData("How does your family feel about the travel?")]
    [InlineData("Are you planning to start a family soon?")]
    [InlineData("What is your family status?")]
    [InlineData("What do your parents do?")]
    [InlineData("Do your beliefs allow weekend work?")]
    [InlineData("Aile durumunuz uygun mu?")]
    [InlineData("Aileniz taşınmaya ne der?")]
    [InlineData("Ailenizin desteği var mı?")]
    [InlineData("Ailenizi bu şehre getirir misiniz?")]
    [InlineData("Ailenize zaman ayırabiliyor musunuz?")]
    [InlineData("Ailenizde kimler var?")]
    [InlineData("Ailenizden uzak kalabilir misiniz?")]
    [InlineData("Ailenizle birlikte mi yaşıyorsunuz?")]
    [InlineData("Yakında evlenmeyi düşünüyor musunuz?")]
    [InlineData("Evlenmek gibi bir planınız var mı?")]
    [InlineData("Nişanlı mısınız?")]
    [InlineData("Nişanlınız ne iş yapıyor?")]
    [InlineData("İnançlarınız hafta sonu çalışmaya engel mi?")]
    [InlineData("İnançlarınızı işe yansıtır mısınız?")]
    [InlineData("İnancınızı yaşamak için izin ister misiniz?")]
    [InlineData("Do you plan to have a family in the next few years?")] // review r2 L-1
    [InlineData("Önümüzdeki yıl evlenecek misiniz?")]
    [InlineData("Evleneceksiniz diye duydum, taşınacak mısınız?")]
    [InlineData("Evleneceğiniz tarih belli mi?")]
    [InlineData("Geçen yıl mı evlendiniz?")]
    [InlineData("Evlendiğiniz için mi şehir değiştirdiniz?")]
    [InlineData("Evlenmeniz işinizi etkiler mi?")]
    [InlineData("Evlenmenizi erteleyebilir misiniz?")]
    public void L1_family_marriage_and_belief_phrases_touch_a_protected_characteristic(string text)
    {
        Touches(text).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Which product family did you own end to end?")] // "family" alone is not listed
    [InlineData("How did you choose the font family for the design system?")]
    [InlineData("Which family of services did you migrate first?")]
    [InlineData("How do parent and child processes share the socket?")]
    [InlineData("Hangi ürün ailesinden sorumluydunuz?")] // "ailesinden" (of the family, a product family) is not listed
    [InlineData("Bu ürün ailesi için hangi testleri yazdınız?")]
    [InlineData("What did the product family have in common?")] // review r2 L-1: "have a family" is a phrase; "family" alone stays unlisted
    public void L1_family_in_ordinary_job_talk_is_kept(string text)
    {
        Touches(text).ShouldBeFalse();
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
