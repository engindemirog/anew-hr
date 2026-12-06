using AnewHr.Application.Common.Documents;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-4 (S2, S7): the masked evidence text replaces every kind of identifying detail by the marker of its kind,
/// in Turkish and English, and keeps the evidence verbatim; the same input always gives the same text.
/// </summary>
public sealed class EvidenceRedactorTests
{
    private static readonly CvIdentity Ayse = new(SyntheticCvs.Ayse.FullName, SyntheticCvs.Ayse.Email, SyntheticCvs.Ayse.Phone);
    private static readonly CvIdentity Oliver = new(SyntheticCvs.Oliver.FullName, SyntheticCvs.Oliver.Email, SyntheticCvs.Oliver.Phone);
    private static readonly CvIdentity Isik = new(SyntheticCvs.Isik.FullName, SyntheticCvs.Isik.Email, SyntheticCvs.Isik.Phone);

    private static string Mask(string text, CvIdentity? identity = null) => EvidenceRedactor.RedactText(text, identity ?? Ayse);

    private static string Join(IEnumerable<string> lines) => string.Join('\n', lines);

    // ---- The name ----

    [Theory]
    [InlineData("Ayşe Nur Yılmaz")]
    [InlineData("AYŞE NUR YILMAZ")]
    [InlineData("ayşe nur yılmaz")]
    [InlineData("Ayse Nur Yilmaz")]
    [InlineData("AYSE NUR YILMAZ")]
    [InlineData("Ayşe   Nur\tYılmaz")]
    public void AC4_the_recorded_name_and_its_parts_are_masked_in_any_case_and_diacritic_form(string written)
    {
        Mask(written).ShouldBe(MaskedName(written));
    }

    private static string MaskedName(string written) =>
        string.Join(string.Empty, System.Text.RegularExpressions.Regex.Split(written, @"(\s+)").Select(part => part.Trim().Length == 0 ? part : "[name]"));

    [Fact]
    public void AC4_the_dotted_and_dotless_i_fold_together()
    {
        Mask("IŞIK ÇAĞLAR ÖZTÜRK, Işık Öztürk, ISIK OZTURK, işık, Isık", Isik)
            .ShouldBe("[name] [name] [name], [name] [name], [name] [name], [name], [name]");
    }

    [Fact]
    public void AC4_a_name_split_across_a_line_break_is_masked_on_both_lines()
    {
        Mask("Brennan-\nHartley, references on request.", Oliver).ShouldBe("[name]-\n[name], references on request.");
    }

    [Fact]
    public void AC4_a_name_part_is_masked_only_as_a_whole_word()
    {
        Mask("Nur, Nuri and Nurdan worked at Yılmazlar Ltd.").ShouldBe("[name], Nuri and Nurdan worked at Yılmazlar Ltd.");
    }

    [Fact]
    public void AC4_a_name_part_of_one_letter_is_not_a_name()
    {
        Mask("A. Brennan joined; a team of 5.", new CvIdentity("A Brennan", null, null)).ShouldBe("A. [name] joined; a team of 5.");
    }

    // ---- E-mail, links, handles ----

    [Theory]
    [InlineData("Mail me: ayse.yilmaz@example.test.", "Mail me: [e-mail].")]
    [InlineData("AYSE.YILMAZ@EXAMPLE.TEST", "[e-mail]")]
    [InlineData("other.person+cv@mail.example.co.uk is mine too", "[e-mail] is mine too")]
    public void AC4_every_email_address_is_masked(string line, string masked) => Mask(line).ShouldBe(masked);

    [Theory]
    [InlineData("https://oliverbh.example.dev/portfolio", "[link]")]
    [InlineData("See http://example.test/cv?id=1.", "See [link].")]
    [InlineData("www.ayseyilmaz.example.test", "[link]")]
    [InlineData("linkedin.com/in/aysenuryilmaz", "[link]")]
    [InlineData("github.com/ayilmaz and gitlab.com/isikozturk", "[link] and [link]")]
    [InlineData("tr.linkedin.com/in/x", "[link]")]
    [InlineData("portfolio: ayse.dev", "portfolio: [link]")]
    [InlineData("medium.com", "[link]")]
    [InlineData("follow @aysenur_y and @dev.team", "follow [link] and [link]")]
    public void AC4_links_with_and_without_a_scheme_and_handles_are_masked(string line, string masked) => Mask(line).ShouldBe(masked);

    [Theory]
    [InlineData("Python, SQL, ASP.NET, Node.js, Vue.js")]
    [InlineData("Reduced costs by 12.5% in 2021.")]
    [InlineData("C#, F#, .NET 8")]
    public void AC4_skills_with_dots_are_not_links(string line) => Mask(line).ShouldBe(line);

    // ---- Phones ----

    [Theory]
    [InlineData("+90 532 123 45 67")]
    [InlineData("+90 (532) 123-45-67")]
    [InlineData("+905321234567")]
    [InlineData("0532 123 45 67")]
    [InlineData("0 (532) 123 45 67")]
    [InlineData("0532.123.45.67")]
    [InlineData("0532-123-45-67")]
    [InlineData("05321234567")]
    [InlineData("532 123 45 67")]
    [InlineData("(532) 123 4567")]
    [InlineData("+44 20 7946 0958")]
    [InlineData("+1 (212) 555-0147")]
    [InlineData("(212) 555-0147")]
    [InlineData("212.555.0147")]
    public void AC4_turkish_and_international_phone_forms_are_masked(string phone)
    {
        Mask($"Tel {phone}.").ShouldBe("Tel [phone].");
    }

    [Theory]
    [InlineData("+90 500 000 12 34")]
    [InlineData("0500 000 12 34")]
    [InlineData("500-000-1234")]
    [InlineData("(0500) 0001234")]
    public void AC4_the_recorded_phone_is_masked_in_any_spelling(string phone)
    {
        Mask($"Call {phone} today").ShouldBe("Call [phone] today");
    }

    [Theory]
    [InlineData("03.2019 – 05.2021")]
    [InlineData("2019 - 2021")]
    [InlineData("01.02.2020 - 31.12.2022")]
    [InlineData("Team of 12, budget 250000 TL, 3 releases")]
    [InlineData("+5 years of experience")]
    public void AC4_work_dates_and_figures_are_not_phones(string line) => Mask(line).ShouldBe(line);

    // ---- Lines replaced whole ----

    [Theory]
    [InlineData("Adres: Moda Mahallesi, Bahariye Caddesi No: 12 Daire 4, 34710 Kadıköy/İstanbul")]
    [InlineData("Bağlarbaşı Mah. Gül Sk. No:7 D:3 Üsküdar")]
    [InlineData("Atatürk Cad. 15/3")]
    [InlineData("Kızılay, Ankara 06420")]
    [InlineData("34710 Kadıköy")]
    [InlineData("Address: 221 Fictional Street, Flat 3, London")]
    [InlineData("221 Fictional St., Apt 3")]
    [InlineData("12 Oak Avenue")]
    [InlineData("4 Mill Road, Leeds")]
    [InlineData("London SW1A 9ZZ")]
    [InlineData("Springfield, IL 62704")]
    public void AC4_address_lines_are_replaced_whole(string line) => Mask(line).ShouldBe("[address]");

    [Theory]
    [InlineData("Doğum Tarihi: 01.02.1990")]
    [InlineData("DOĞUM TARİHİ 01.02.1990")]
    [InlineData("Doğum Yeri: Trabzon")]
    [InlineData("Yaş: 34")]
    [InlineData("Cinsiyet: Kadın")]
    [InlineData("Medeni Hal: Evli")]
    [InlineData("Medeni durumu - Bekar")]
    [InlineData("Uyruk: T.C.")]
    [InlineData("Askerlik Durumu: Muaf")]
    [InlineData("Askerlik: Tamamlandı (2015)")]
    [InlineData("Ehliyet: B")]
    [InlineData("Din: —")]
    [InlineData("Sağlık durumu: İyi")]
    [InlineData("Fotoğraf: ekte")]
    [InlineData("Date of birth: 14 March 1991")]
    [InlineData("Date of birth 14 March 1991")]
    [InlineData("DOB: 14/03/1991")]
    [InlineData("Age: 33")]
    [InlineData("Gender: Male")]
    [InlineData("Sex - F")]
    [InlineData("Marital status: Single")]
    [InlineData("Nationality: British")]
    [InlineData("Military service: Completed")]
    [InlineData("Place of birth: Leeds")]
    [InlineData("Driving licence: B")]
    [InlineData("Religion: none")]
    [InlineData("Health: good")]
    [InlineData("Photo: attached")]
    [InlineData("• Nationality: British")]
    [InlineData("Languages: English | Nationality: British")]
    public void AC4_lines_labelled_with_a_personal_detail_are_replaced_whole(string line) => Mask(line).ShouldBe("[personal detail]");

    [Theory]
    [InlineData("Health tech platform for 2 million patients")]
    [InlineData("Agency work for public clients")]
    [InlineData("Born to build: hackathon winner")]
    [InlineData("Photography club lead")]
    [InlineData("Roadmap owner for the payments team")]
    [InlineData("Dinamik raporlama ekranları geliştirdim")]
    public void AC4_ordinary_words_that_resemble_a_label_stay(string line) => Mask(line).ShouldBe(line);

    [Fact]
    public void AC4_indentation_of_a_replaced_line_is_kept()
    {
        Mask("    Gender: Male").ShouldBe("    [personal detail]");
    }

    // ---- The fixtures as a whole ----

    [Fact]
    public void AC4_the_turkish_cv_holds_no_identifying_detail_and_keeps_its_evidence_and_pages()
    {
        IReadOnlyList<CvSection> masked = EvidenceRedactor.Redact(
            [new CvSection(1, Join(SyntheticCvs.TurkishPage1)), new CvSection(2, Join(SyntheticCvs.TurkishPage2))], Ayse);

        masked.Select(s => s.Number).ShouldBe([1, 2]);
        string all = string.Join('\n', masked.Select(s => s.Text));
        foreach (string leak in new[] { "Ayşe", "AYŞE", "ayşe", "Yılmaz", "YILMAZ", "yılmaz", "Nur", "NUR", "@", "example.test", "linkedin", "github", "500", "Moda", "34710", "1990", "Kadın", "Evli", "Muaf", "T.C." })
        {
            all.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        foreach (string evidence in SyntheticCvs.TurkishEvidence)
        {
            all.ShouldContain(evidence, Case.Sensitive);
        }

        masked[0].Text.Split('\n').ShouldBe(
        [
            "[name] [name] [name]",
            "Kıdemli Muhasebe Uzmanı",
            "E-posta: [e-mail] | Tel: [phone]",
            "[link] · [link] · [link]",
            "[address]",
            "[personal detail]",
            "[personal detail]",
            "[personal detail]",
            "[personal detail]",
            "[personal detail]",
            "DENEYİM",
            "Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)",
            "Aylık kapanış süresini 5 günden 3 güne indirdim.",
        ]);
        masked[1].Text.Split('\n')[4].ShouldBe("Referans: [personal detail]"); // fix round 7 (triage R7-T1, VERIFY R5-F1)
        masked[1].Text.Split('\n')[5].ShouldBe("Kişisel site: [link]");
    }

    [Fact]
    public void AC4_the_english_cv_holds_no_identifying_detail_and_keeps_its_evidence()
    {
        string masked = EvidenceRedactor.Redact([new CvSection(1, Join(SyntheticCvs.EnglishPage))], Oliver)[0].Text;

        foreach (string leak in new[] { "Oliver", "OLIVER", "Brennan", "Hartley", "@", "example", "7946", "555", "Fictional", "SW1A", "1991", "Male", "Single", "British", "attached", "Not applicable" })
        {
            masked.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        foreach (string evidence in SyntheticCvs.EnglishEvidence)
        {
            masked.ShouldContain(evidence, Case.Sensitive);
        }

        masked.Split('\n')[2].ShouldBe("[e-mail] · [phone] · [link]");
        masked.Split('\n')[17].ShouldBe("Contact [name] on twitter [link] or call [phone].");
    }

    [Fact]
    public void AC4_the_turkish_docx_paragraphs_hold_no_identifying_detail_and_keep_their_evidence()
    {
        string masked = EvidenceRedactor.RedactText(Join(SyntheticCvs.TurkishDocxParagraphs), Isik);

        foreach (string leak in new[] { "Işık", "IŞIK", "Çağlar", "ÇAĞLAR", "Öztürk", "ÖZTÜRK", "@", "gitlab", "98 76", "31", "Bağlarbaşı", "Üsküdar" })
        {
            masked.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        foreach (string evidence in SyntheticCvs.TurkishDocxEvidence)
        {
            masked.ShouldContain(evidence, Case.Sensitive);
        }

        masked.Split('\n')[^1].ShouldBe("[name] bu projede ekibin lideriydi.");
    }

    [Fact]
    public void AC4_masking_twice_gives_identical_text_and_never_changes_what_it_keeps()
    {
        CvSection[] sections = [new CvSection(1, Join(SyntheticCvs.TurkishPage1)), new CvSection(2, Join(SyntheticCvs.TurkishPage2))];

        IReadOnlyList<CvSection> first = EvidenceRedactor.Redact(sections, Ayse);
        IReadOnlyList<CvSection> second = EvidenceRedactor.Redact(sections, Ayse);

        second.ShouldBe(first);
        EvidenceRedactor.Redact(first, Ayse).ShouldBe(first, "masking the masked text changes nothing more");
    }

    [Fact]
    public void AC4_markup_and_other_languages_stay_exactly_as_written()
    {
        const string line = "<b>Led</b> & \"shipped\" — 第一 ünite; Ελληνικά";

        Mask(line).ShouldBe(line);
    }

    [Fact]
    public void AC9_the_identity_never_prints_its_values()
    {
        Ayse.ToString().ShouldBe(nameof(CvIdentity));
    }
}
