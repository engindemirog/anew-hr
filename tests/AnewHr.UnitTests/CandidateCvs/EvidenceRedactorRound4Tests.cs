using System.Globalization;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-4, fix round 4 (R-06): inside a personal or references block a line is never guessed to be a heading.
/// The block ends only at a listed heading (folded, a hyphen read as a space, a trailing colon dropped), at a line whose
/// words — connectors aside — are all heading words, or at the block's cap (review M-1). A degree of disability and a
/// visa's validity are values of their own labels (review L-1, Info).
/// </summary>
public sealed class EvidenceRedactorRound4Tests
{
    private static readonly CvIdentity Ayse = new(SyntheticCvs.Ayse.FullName, SyntheticCvs.Ayse.Email, SyntheticCvs.Ayse.Phone);

    private const string Evidence = "Kızılay gençlik kolu, 2015 – 2018";

    private static string Mask(string text) => EvidenceRedactor.RedactText(text, Ayse);

    private static string Masked(int lines) => string.Join('\n', Enumerable.Repeat(EvidenceRedactor.PersonalDetailMarker, lines));

    private static string Title(string folded) =>
        string.Join(' ', folded.Split(' ').Select(w => HeadingConnectorsOrShort(w) ? w : char.ToUpperInvariant(w[0]) + w[1..]));

    private static bool HeadingConnectorsOrShort(string word) => word.Length == 0 || EvidenceRedactor.HeadingConnectors.Contains(word);

    // ---- M-1: the review's titles and institutions ----

    [Theory]
    [InlineData("Project Manager")]
    [InlineData("Training Manager")]
    [InlineData("Career Advisor")]
    [InlineData("Faculty of Education")]
    [InlineData("Eğitim Fakültesi")]
    [InlineData("Kariyer Merkezi")]
    [InlineData("Eğitim Vakfı")]
    [InlineData("PROJECT MANAGER")]
    [InlineData("Proje Yöneticisi")]
    [InlineData("Eğitim Koordinatörü")]
    [InlineData("Head of Education Projects")]
    public void AC4_M1_a_referee_title_or_institution_made_of_heading_words_does_not_end_a_references_block(string line)
    {
        Mask($"References\nElif Demirtaş\n{line}\nCan Ertürk\n+44 20 7946 0999").ShouldBe("References\n" + Masked(4));
        Mask($"REFERANSLAR\nElif Demirtaş\n{line}\nCan Ertürk").ShouldBe("REFERANSLAR\n" + Masked(3));
    }

    [Fact]
    public void AC4_M1_a_title_made_of_heading_words_does_not_end_a_personal_block()
    {
        Mask("Personal details\nNationality: Irish\nTraining Manager\nIrish\nExperience\nPlatform engineer, Northwind (2019 – 2024)")
            .ShouldBe("Personal details\n" + Masked(3) + "\nExperience\nPlatform engineer, Northwind (2019 – 2024)");
    }

    /// <summary>
    /// The systemic guard (R-06): every word of the redactor's own heading-word list, crossed with the nouns that make a
    /// title or an institution, between two referees — the second referee stays masked. A word added to the list, or a
    /// share-of-heading-words rule brought back, fails here.
    /// </summary>
    public static TheoryData<string> TitlesAndInstitutions()
    {
        string[] after = ["Manager", "Coordinator", "Advisor", "Director", "Lead", "Fakültesi", "Merkezi", "Müdürü", "Uzmanı", "Vakfı", "Bölümü", "Koordinatörü"];
        string[] before = ["Faculty of", "Department of"];
        var data = new TheoryData<string>();
        foreach (string word in EvidenceRedactor.HeadingWords.Order(StringComparer.Ordinal))
        {
            string titled = Title(word);
            foreach (string line in after.Select(n => $"{titled} {n}").Concat(before.Select(n => $"{n} {titled}")))
            {
                data.Add(line);
                data.Add(line.ToUpper(CultureInfo.GetCultureInfo("tr-TR")));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(TitlesAndInstitutions))]
    public void AC4_M1_no_title_or_institution_built_from_a_heading_word_ends_a_references_block(string line)
    {
        Mask($"References\nElif Demirtaş\n{line}\nCan Ertürk").ShouldBe("References\n" + Masked(3));
    }

    // ---- M-1: every listed heading still ends a block ----

    public static TheoryData<string> ListedSectionHeadings()
    {
        var data = new TheoryData<string>();
        foreach (string heading in EvidenceRedactor.SectionHeadings.Order(StringComparer.Ordinal))
        {
            data.Add(heading);
            data.Add(Title(heading));
            data.Add(heading.ToUpperInvariant() + ":");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ListedSectionHeadings))]
    public void AC4_M1_every_listed_section_heading_ends_a_references_block(string heading)
    {
        Mask($"References\nElif Demirtaş\n{heading}\n{Evidence}").ShouldBe($"References\n[personal detail]\n{heading}\n{Evidence}");
    }

    public static TheoryData<string> ListedPersonalHeadings() => [.. EvidenceRedactor.PersonalHeadings.Order(StringComparer.Ordinal).Select(Title)];

    [Theory]
    [MemberData(nameof(ListedPersonalHeadings))]
    public void AC4_M1_every_listed_personal_heading_starts_a_new_block(string heading)
    {
        Mask($"Experience\n{Evidence}\n{heading}\nCan Ertürk").ShouldBe($"Experience\n{Evidence}\n{heading}\n[personal detail]");
    }

    [Theory]
    [InlineData("Bilgisayar Bilgisi")]
    [InlineData("Bilgisayar Bilgileri")]
    [InlineData("Yabancı Dil Bilgisi")]
    [InlineData("Teknik Bilgiler")]
    [InlineData("Dil Becerileri")]
    [InlineData("Kurs ve Seminerler")]
    [InlineData("Sertifikalar")]
    [InlineData("Projeler")]
    [InlineData("Gönüllü Çalışmalar")]
    [InlineData("Hobiler")]
    [InlineData("İlgi Alanları")]
    [InlineData("Ödüller")]
    [InlineData("Yayınlar")]
    [InlineData("Üyelikler")]
    [InlineData("Ek Bilgiler")]
    [InlineData("YABANCI DİL BİLGİSİ")]
    [InlineData("Skills")]
    [InlineData("Computer Skills")]
    [InlineData("Languages")]
    [InlineData("Foreign Languages")]
    [InlineData("Certificates")]
    [InlineData("Courses and Seminars")]
    [InlineData("Courses & Seminars")]
    [InlineData("Projects")]
    [InlineData("Personal Projects")]
    [InlineData("Volunteer Work")]
    [InlineData("Hobbies")]
    [InlineData("Interests")]
    [InlineData("Awards")]
    [InlineData("Publications")]
    [InlineData("Memberships")]
    [InlineData("Technical Skills")]
    [InlineData("Open-source")]
    [InlineData("Work-experience:")]
    [InlineData("İş-deneyimi")]
    [InlineData("Kurslar / Sertifikalar")]
    public void AC4_M1_a_real_cv_section_heading_ends_a_references_block(string heading)
    {
        Mask($"Referanslar\nElif Demirtaş\n{heading}\n{Evidence}").ShouldBe($"Referanslar\n[personal detail]\n{heading}\n{Evidence}");
    }

    [Theory]
    [InlineData("Leadership Highlights")]
    [InlineData("Mesleki Faaliyetler")]
    [InlineData("Talks and Conferences")]
    public void AC4_M1_an_unlisted_line_of_heading_words_only_ends_a_references_block(string heading)
    {
        Mask($"References\nElif Demirtaş\n{heading}\n{Evidence}").ShouldBe($"References\n[personal detail]\n{heading}\n{Evidence}");
    }

    // ---- L-1: a degree of disability ----

    [Theory]
    [InlineData("Disability 40%")]
    [InlineData("Disability 40 %")]
    [InlineData("Engelli 40%")]
    [InlineData("Engelli %40")]
    [InlineData("Engellilik 40")]
    [InlineData("Engellilik %40")]
    [InlineData("Engellilik oranı %40")]
    [InlineData("Engellilik Oranı 40")]
    [InlineData("Engelli yüzde 40")]
    [InlineData("Disability rate 40%")]
    [InlineData("Disability 40 percent")]
    [InlineData("Disability degree 40%")]
    [InlineData("Engellilik derecesi %40")]
    public void AC4_L1_a_degree_of_disability_is_masked(string line) => Mask(line).ShouldBe(EvidenceRedactor.PersonalDetailMarker);

    [Theory]
    [InlineData("Engellilik\n%40")]
    [InlineData("Disability\n40%")]
    public void AC4_L1_a_degree_of_disability_under_its_label_is_masked(string text) => Mask(text).ShouldBe(Masked(2));

    [Theory]
    [InlineData("Disability inclusion programme lead")]
    [InlineData("Disability 2021 – 2023 awareness training")]
    [InlineData("Disability 40 staff trained")]
    [InlineData("Engelli erişimi 2022 projesi")]
    public void AC4_L1_a_disability_line_without_a_degree_stays(string line) => Mask(line).ShouldBe(line);

    // ---- Info: a visa's validity ----

    [Theory]
    [InlineData("Visa valid until 2027")]
    [InlineData("Visa valid until March 2027")]
    [InlineData("Visa until 2026")]
    [InlineData("Visa expires 2026")]
    [InlineData("Visa expires 03/2026")]
    [InlineData("Vize 2026 sonuna kadar")]
    [InlineData("Vize 2026 sonuna kadar geçerli")]
    [InlineData("Vize 2027'ye kadar geçerli")]
    [InlineData("Vize 31.12.2026 tarihine kadar geçerli")]
    [InlineData("Vize geçerli 2027")]
    [InlineData("Vize geçerlilik 2027")]
    public void AC4_Info_a_visa_validity_is_masked(string line) => Mask(line).ShouldBe(EvidenceRedactor.PersonalDetailMarker);

    [Theory]
    [InlineData("Visa\nValid until 2027")]
    [InlineData("Vize\n2026 sonuna kadar geçerli")]
    public void AC4_Info_a_visa_validity_under_its_label_is_masked(string text) => Mask(text).ShouldBe(Masked(2));

    [Theory]
    [InlineData("Visa 2019 – 2022")]
    [InlineData("Visa expansion until 2027")]
    [InlineData("Vize işlemleri 2026 sonuna kadar")]
    [InlineData("Health valid until 2027")]
    [InlineData("Photo until 2026 freelance")]
    [InlineData("Valid until 2027")]
    public void AC4_Info_validity_words_are_a_value_of_a_visa_label_only(string line) => Mask(line).ShouldBe(line);
}
