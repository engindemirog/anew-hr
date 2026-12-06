using AnewHr.Application.Features.CandidateCvs;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-4, fix round 3: a personal or references block ends only at a known heading or a line that is visibly a
/// heading made of heading words — not at an institution's name or a label line (review M-2); a year or a range is a
/// value only for a label about birth, age or military service, and a licence's class only where it stands as a class
/// (review L-1); a line saying references are given on request is not a personal detail (VERIFY R3-F3).
/// </summary>
public sealed class EvidenceRedactorRound3Tests
{
    private static readonly CvIdentity Ayse = new(SyntheticCvs.Ayse.FullName, SyntheticCvs.Ayse.Email, SyntheticCvs.Ayse.Phone);

    private static string Mask(string text) => EvidenceRedactor.RedactText(text, Ayse);

    private static string Masked(int lines) => string.Join('\n', Enumerable.Repeat(EvidenceRedactor.PersonalDetailMarker, lines));

    // ---- M-2: an institution's name or a label line does not end the block ----

    [Fact]
    public void AC4_M2_a_university_named_with_teknik_does_not_end_a_references_block()
    {
        Mask("REFERANSLAR\nProf. Dr. Kerem Aydınlı\nOrta Doğu Teknik Üniversitesi\nSelin Karaca\nBilişim Danışmanı, Mavi Liman\nselin.karaca@example.test")
            .ShouldBe("REFERANSLAR\n" + Masked(5));
    }

    [Fact]
    public void AC4_M2_a_university_named_with_open_does_not_end_a_references_block()
    {
        Mask("References\nMarcus Wendell\nOpen University\nPriya Lomax\nSenior Lecturer\n+44 20 7946 0999")
            .ShouldBe("References\n" + Masked(5));
    }

    [Fact]
    public void AC4_M2_a_label_line_holding_a_heading_word_does_not_end_a_personal_block()
    {
        Mask("Personal details\nNationality: Irish\nWork permit\nUK Skilled Worker visa\nExperience\nPlatform engineer, Northwind (2019 – 2024)")
            .ShouldBe("Personal details\n" + Masked(3) + "\nExperience\nPlatform engineer, Northwind (2019 – 2024)");
    }

    [Theory]
    [InlineData("Community Health Partnership")]
    [InlineData("Research Council of Northwind")]
    [InlineData("Açık Kaynak Vakfı")]
    [InlineData("Additional Information Services Ltd")]
    public void AC4_M2_an_institution_holding_a_dropped_heading_word_does_not_end_a_references_block(string institution)
    {
        Mask($"References\nElif Demirtaş\n{institution}\nCan Ertürk").ShouldBe("References\n" + Masked(3));
    }

    /// <summary>
    /// The systemic guard (R-06): every word that forms an institution's name, before every kind of institution, inside a
    /// references block — the referee after it stays masked. A word added back to the heading words fails here.
    /// </summary>
    public static TheoryData<string> Institutions =>
    [
        .. from prefix in new[] { "Open", "Teknik", "Research", "Community", "Work", "Açık Kaynak", "Additional", "Information", "Ek", "Bilgiler" }
           from kind in new[] { "University", "Üniversitesi", "Institute", "Enstitüsü", "Foundation", "Vakfı", "Council", "Trust" }
           select $"{prefix} {kind}",
    ];

    [Theory]
    [MemberData(nameof(Institutions))]
    public void AC4_M2_no_institution_formed_with_a_dropped_word_ends_a_references_block(string institution)
    {
        Mask($"References\nElif Demirtaş\n{institution}\nCan Ertürk").ShouldBe("References\n" + Masked(3));
    }

    [Theory]
    [InlineData("Open-source contributions")]
    [InlineData("GÖNÜLLÜ ÇALIŞMALAR VE KATKILAR")]
    [InlineData("Volunteer Experience")]
    [InlineData("Additional information")]
    [InlineData("Ek bilgiler")]
    public void AC4_M2_a_heading_still_ends_a_references_block(string heading)
    {
        Mask($"References\nElif Demirtaş\n{heading}\nKızılay gençlik kolu, 2015 – 2018")
            .ShouldBe($"References\n[personal detail]\n{heading}\nKızılay gençlik kolu, 2015 – 2018");
    }

    // ---- L-1: value kinds per label ----

    [Theory]
    [InlineData("Visa 2019 – 2022")]
    [InlineData("Visa\n2019 – 2022")]
    [InlineData("Health 2020 Programme lead")]
    [InlineData("Licence A2 English level")]
    [InlineData("Vize 2018 – 2020 Avrupa operasyonları")]
    [InlineData("Sağlık 2021 – halen dijital dönüşüm")]
    [InlineData("Photo 2015 – present, freelance")]
    [InlineData("Licence 2019 – 2022 renewals programme")]
    [InlineData("Health May 2020 – June 2021 rollout")]
    public void AC4_L1_a_year_or_range_is_not_a_value_of_a_visa_health_photo_or_licence_label(string line) => Mask(line).ShouldBe(line);

    [Theory]
    [InlineData("Age 34")]
    [InlineData("Born 1991")]
    [InlineData("Doğum 1990")]
    [InlineData("Yaş 34")]
    [InlineData("Askerlik 2014 – 2015")]
    [InlineData("Military 2010 – 2012")]
    [InlineData("Licence B")]
    [InlineData("Licence Class B")]
    [InlineData("Licence Full UK")]
    [InlineData("Licence B, clean")]
    [InlineData("Licence B sınıfı")]
    [InlineData("Visa: 2019 – 2022")]
    public void AC4_L1_a_value_of_its_own_kind_is_still_masked(string line) => Mask(line).ShouldBe(EvidenceRedactor.PersonalDetailMarker);

    // ---- R3-F3: references on request ----

    [Theory]
    [InlineData("References", "Available on request.")]
    [InlineData("REFERANSLAR", "İstenildiğinde sunulacaktır.")]
    [InlineData("Referees", "References available on request")]
    [InlineData("Referanslar", "Referanslar talep halinde verilecektir")]
    [InlineData("References", "Available upon request")]
    public void AC4_R3F3_references_given_on_request_stay(string heading, string line)
    {
        Mask($"{heading}\n{line}").ShouldBe($"{heading}\n{line}");
        Mask(line).ShouldBe(line);
    }

    [Fact]
    public void AC4_R3F3_a_referee_after_an_on_request_line_is_still_masked()
    {
        Mask("References\nAvailable on request.\nSelin Karaca, Mavi Liman").ShouldBe("References\nAvailable on request.\n[personal detail]");
    }
}
