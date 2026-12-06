using System.Globalization;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-4, fix round 6 (R-06, review round 6 M-1): an uncapped references block must end at every core section
/// of a CV, also when its heading is inflected (a Turkish possessive or plural, an English plural) or a common synonym;
/// and a <c>Referans:</c> label under one job is not a section heading, so it keeps the 12-line cap.
/// </summary>
public sealed class EvidenceRedactorRound6Tests
{
    private static readonly CvIdentity Ayse = new(SyntheticCvs.Ayse.FullName, SyntheticCvs.Ayse.Email, SyntheticCvs.Ayse.Phone);

    private const string Employer = "Kestrel Lojistik A.Ş. — Kıdemli Muhasebe Uzmanı, 2019 – 2024";

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private static string Mask(string text) => EvidenceRedactor.RedactText(text, Ayse);

    private static string Masked(int lines) => string.Join('\n', Enumerable.Repeat(EvidenceRedactor.PersonalDetailMarker, lines));

    /// <summary>The review's core-section names and the common synonyms it did not name (en + tr), as CVs write them.</summary>
    private static readonly string[] CoreHeadings =
    [
        // Review round 6 M-1.
        "Deneyimlerim", "İş Deneyimlerim", "Eğitim Bilgilerim", "Yetkinliklerim", "Sertifikalarım", "Öğrenim Durumu",
        "Çalışma Deneyimi", "İş Tecrübeleri", "Profesyonel Deneyim", "Kişisel Yetenekler", "Diğer", "Experiences",
        "Work Experiences", "Professional Experiences", "Licenses & Certifications", "Programming Languages",
        "Professional Background", "Employment Record", "Areas of Expertise",

        // Common synonyms.
        "Professional Experience", "Career History", "Employment History", "Qualifications", "Core Competencies",
        "Key Skills", "Achievements", "Eğitim Durumu", "Öğrenim Bilgileri", "Mesleki Deneyim", "Uzmanlık Alanları",
        "Beceriler", "Yetenekler", "Diller",
    ];

    /// <summary>Inflected forms no list holds whole: only the suffix normalisation of the last word reaches a listed key.</summary>
    private static readonly string[] InflectedHeadings =
    [
        "Becerilerim", "Yeteneklerim", "Kurslarım", "Eğitimlerim", "Ödüllerim", "Başarılarım", "Hobilerim", "Mesleki Deneyimim",
        "Mesleki Deneyimlerim", "İş Deneyimim", "Yabancı Dillerim", "Teknik Becerilerim", "Sertifikalarımız", "Üyeliklerim",
        "Projelerimiz", "Teaching Experiences", "Research Experiences", "Volunteer Experiences", "Leadership Experiences",
        "Relevant Experiences", "Career Objectives",
    ];

    public static TheoryData<string> CoreHeadingVariants()
    {
        var data = new TheoryData<string>();
        foreach (string heading in CoreHeadings.Concat(InflectedHeadings))
        {
            data.Add(heading);
            data.Add(heading + ":");
            data.Add(heading.ToUpper(Turkish));
            data.Add(heading.ToUpper(Turkish) + ":");
        }

        return data;
    }

    /// <summary>The systemic guard of fix round 6: References → a core-heading variant → an employer line that must be kept.</summary>
    [Theory]
    [MemberData(nameof(CoreHeadingVariants))]
    public void AC4_M1_every_core_heading_variant_ends_a_references_block_and_the_employer_after_it_is_kept(string heading)
    {
        Mask($"References\nElif Demirtaş\n+44 20 7946 0101\n{heading}\n{Employer}")
            .ShouldBe($"References\n{Masked(2)}\n{heading}\n{Employer}");
        Mask($"REFERANSLAR\nSelvi Ormanbaşı\nEğitim Koordinatörü\n{heading}\n{Employer}")
            .ShouldBe($"REFERANSLAR\n{Masked(2)}\n{heading}\n{Employer}");
    }

    [Theory]
    [MemberData(nameof(InflectedForms))]
    public void AC4_M1_the_inflected_forms_are_not_listed_whole(string heading)
    {
        // Pins that the corpus above proves the suffix normalisation, not a list entry.
        EvidenceRedactor.SectionHeadings.ShouldNotContain(EvidenceRedactor.Fold(heading).Text.Replace('-', ' '));
    }

    public static TheoryData<string> InflectedForms() => [.. InflectedHeadings];

    /// <summary>
    /// The precision side: words a references block holds (a table's column names read one per line, an institution, a
    /// course) whose suffix form is no listed key. Compared one-sided (the line's forms against the list as written), they
    /// stay in the block; a rule that also inflected the list (`Kurs` = `Kurslar` → `kurs`, `Deneyler` → `deney` =
    /// `Deneyim` → `deney`) would end the block and keep the next referee.
    /// </summary>
    [Theory]
    [InlineData("Kurum")]
    [InlineData("Kurumu")]
    [InlineData("Deneyler")]
    [InlineData("Kurs")]
    [InlineData("Ünvanı")]
    [InlineData("Görevi")]
    [InlineData("Pozisyon")]
    [InlineData("Company")]
    [InlineData("Position")]
    [InlineData("Relationship")]
    [InlineData("Diller Okulu")]
    [InlineData("Eğitimciler Derneği")]
    public void AC4_M1_a_word_whose_suffix_form_is_no_listed_key_does_not_end_a_references_block(string line)
    {
        Mask($"References\nElif Demirtaş\n{line}\nCan Ertürk").ShouldBe("References\n" + Masked(3));
        Mask($"REFERANSLAR\nElif Demirtaş\n{line.ToUpper(Turkish)}\nCan Ertürk").ShouldBe("REFERANSLAR\n" + Masked(3));
    }

    // ---- The opening rule: a references heading at section level opens the uncapped block, a job's label does not ----

    private static readonly string JobTail = string.Join('\n', Enumerable.Range(1, 10).Select(i => $"Aylık kapanış raporu hazırlığı, adım {i}"));

    [Theory]
    [InlineData("İş Deneyimi", "Referans:")]
    [InlineData("Work Experience", "Reference:")]
    [InlineData("Deneyim", "Referee:")]
    [InlineData("Professional Experience", "Reference:")]
    public void AC4_M1_a_singular_reference_label_under_a_job_does_not_open_the_uncapped_block(string section, string label)
    {
        string text = $"{section}\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\n{label}\nMert Yalçınkaya\n0 (532) 000 11 22\n{JobTail}\n{Employer}";

        // Fix round 7 (triage R7-T1, VERIFY R5-F2): the job label's block ends after 5 lines (no date range here).
        string rest = string.Join('\n', JobTail.Split('\n').Skip(3));
        Mask(text).ShouldBe($"{section}\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\n{label}\n{Masked(5)}\n{rest}\n{Employer}");
    }

    private static readonly string FourReferees = string.Join('\n', Enumerable.Range(1, 4).SelectMany(i => new[]
    {
        $"Referee number {i} name line", $"Head of Operations {i}", $"Kestrelmoor Rail Ltd {i}", $"+44 20 7946 010{i}",
    }));

    [Theory]
    [InlineData("İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferanslar:")]
    [InlineData("Work Experience\nPlatform engineer, Northwind (2019 – 2024)\nReferences:")]
    [InlineData("Work Experience\nPlatform engineer, Northwind (2019 – 2024)\nReferences")]
    [InlineData("İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferans")]
    [InlineData("İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nREFERANS:")]
    [InlineData("İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\n\nReferans:")]
    [InlineData("Gönüllü Çalışmalar\nKızılay gençlik kolu, 2015 – 2018\nReferans:")]
    [InlineData("Muhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReference:")]
    public void AC4_M1_a_references_heading_at_section_level_opens_the_uncapped_block(string before)
    {
        Mask($"{before}\n{FourReferees}").ShouldEndWith($"\n{Masked(16)}");
    }

    [Fact]
    public void AC4_M1_a_reference_label_with_its_value_on_the_same_line_opens_no_block()
    {
        string text = $"İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferans: Mert Yalçınkaya\n{JobTail}\n{Employer}";

        // Fix round 7 (triage R7-T1, VERIFY R5-F1): the value on the label's line is masked; the lines after it are kept.
        Mask(text).ShouldBe(text.Replace("Referans: Mert Yalçınkaya", "Referans: [personal detail]", StringComparison.Ordinal));
    }

    [Fact]
    public void AC4_M1_a_reference_label_on_a_new_page_opens_the_uncapped_block()
    {
        CvSection[] pages =
        [
            new(1, "İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)"),
            new(2, $"Referans:\n{FourReferees}"),
        ];

        EvidenceRedactor.Redact(pages, Ayse)[1].Text.ShouldBe($"Referans:\n{Masked(16)}");
    }

    // ---- 'Diğer' is a heading, but also a gender's value after its label ----

    [Theory]
    [InlineData("Cinsiyet\nDiğer")]
    [InlineData("Kişisel Bilgiler\nCinsiyet\nDiğer")]
    public void AC4_M1_diger_after_a_label_waiting_for_its_value_is_the_value_not_a_heading(string text)
    {
        Mask(text).ShouldNotContain("Diğer");
    }

    [Fact]
    public void AC4_M1_every_jobs_section_heading_is_a_listed_section_heading()
    {
        EvidenceRedactor.SectionHeadings.IsSupersetOf(EvidenceRedactor.ExperienceHeadings).ShouldBeTrue();
    }
}
