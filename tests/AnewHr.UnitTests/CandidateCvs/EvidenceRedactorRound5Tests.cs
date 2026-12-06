using AnewHr.Application.Common.Documents;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-4, fix round 5: a references block has no line cap — it runs to the next listed heading, a line made only
/// of heading words, or the end of the text, across a page break (review round 5 L-2, VERIFY R4-F1: a fourth referee, or
/// the tail of a third of five lines, was kept after the 12th line). A personal-details or contact block keeps its 12-line
/// cap. A heading written with <c>&amp;</c> without spaces is read as one written with spaces (review round 5 I-4).
/// </summary>
public sealed class EvidenceRedactorRound5Tests
{
    private static readonly CvIdentity Ayse = new(SyntheticCvs.Ayse.FullName, SyntheticCvs.Ayse.Email, SyntheticCvs.Ayse.Phone);

    private const string Evidence = "Kızılay gençlik kolu, 2015 – 2018";

    private static string Mask(string text) => EvidenceRedactor.RedactText(text, Ayse);

    private static string Masked(int lines) => string.Join('\n', Enumerable.Repeat(EvidenceRedactor.PersonalDetailMarker, lines));

    /// <summary>Synthetic referees: a name, a title, an institution, a phone and (with five lines) an e-mail.</summary>
    private static readonly string[][] Referees =
    [
        ["Rufus Tenterden", "Head of Operations", "Kestrelmoor Rail Ltd", "+44 20 7946 0101", "rufus.tenterden@kestrelmoor.example.test"],
        ["Selvi Ormanbaşı", "Eğitim Koordinatörü", "Orta Doğu Teknik Üniversitesi", "0 (532) 000 11 22", "selvi.ormanbasi@odtu.example.test"],
        ["Tobias Wrexley", "Training Manager", "Northgate Energy plc", "+44 161 496 0102", "t.wrexley@northgate.example.test"],
        ["Oğuz Kıyıboyu", "Öğretim Görevlisi", "Eğitim Fakültesi", "0 (212) 000 33 44", "oguz.kiyiboyu@egitim.example.test"],
        ["Annika Pellowe", "Career Advisor", "Faculty of Education", "+44 117 496 0103", "annika.pellowe@uni.example.test"],
        ["Kerem Taşyaka", "Proje Yöneticisi", "Kariyer Merkezi", "0 (312) 000 55 66", "kerem.tasyaka@kariyer.example.test"],
    ];

    private static string RefereeLines(int count, int linesEach) =>
        string.Join('\n', Referees.Take(count).SelectMany(r => r.Take(linesEach)));

    [Fact]
    public void AC4_L2_four_referees_of_four_lines_are_all_masked_and_the_section_after_a_listed_heading_is_kept()
    {
        string text = $"References\n{RefereeLines(4, 4)}\nLanguages\nTurkish (native), English (C1)";

        Mask(text).ShouldBe($"References\n{Masked(16)}\nLanguages\nTurkish (native), English (C1)");
    }

    [Fact]
    public void AC4_L2_six_referees_of_five_lines_are_all_masked_and_the_section_after_a_listed_heading_is_kept()
    {
        string text = $"REFERANSLAR\n{RefereeLines(6, 5)}\nBilgisayar Bilgisi\nExcel, SQL, Power BI";

        string masked = Mask(text);

        masked.ShouldBe($"REFERANSLAR\n{Masked(30)}\nBilgisayar Bilgisi\nExcel, SQL, Power BI");
        foreach (string line in Referees.SelectMany(r => r))
        {
            masked.ShouldNotContain(line);
        }
    }

    [Fact]
    public void AC4_L2_referees_with_a_numbered_line_each_are_all_masked()
    {
        string text = "Referanslar\n" + string.Join('\n', Referees.Take(3).Select((r, i) => $"Referans {i + 1}\n" + string.Join('\n', r.Take(4))))
            + "\nKurs ve Seminerler\n" + Evidence;

        Mask(text).ShouldBe($"Referanslar\n{Masked(15)}\nKurs ve Seminerler\n{Evidence}");
    }

    [Fact]
    public void AC4_L2_a_references_block_without_a_heading_after_it_runs_to_the_end_of_the_text()
    {
        Mask($"Referees\n{RefereeLines(6, 5)}").ShouldBe($"Referees\n{Masked(30)}");
    }

    [Fact]
    public void AC4_L2_a_references_block_runs_across_a_page_break_to_the_next_heading()
    {
        CvSection[] pages =
        [
            new(1, $"Experience\nPlatform engineer, Northwind (2019 – 2024)\nReferences\n{RefereeLines(3, 5)}"),
            new(2, $"{string.Join('\n', Referees.Skip(3).SelectMany(r => r))}\nCourses and Seminars\n{Evidence}"),
        ];

        IReadOnlyList<CvSection> masked = EvidenceRedactor.Redact(pages, Ayse);

        masked[0].Text.ShouldBe($"Experience\nPlatform engineer, Northwind (2019 – 2024)\nReferences\n{Masked(15)}");
        masked[1].Text.ShouldBe($"{Masked(15)}\nCourses and Seminars\n{Evidence}");
    }

    [Fact]
    public void AC4_L2_an_unlisted_heading_after_references_is_masked_to_the_end_of_the_section_accepted_over_masking()
    {
        // The cost of an uncapped references block (docs/security.md, Accepted over-masking): a section whose heading is
        // neither listed nor made only of heading words is masked until a listed heading.
        string clubs = string.Join('\n', Enumerable.Range(1, 14).Select(i => $"Satranç kulübü etkinliği {i}, 2016"));
        Mask($"Referanslar\n{RefereeLines(1, 4)}\nSosyal Kulüpler\n{clubs}\nDiller\nİngilizce (C1)")
            .ShouldBe($"Referanslar\n{Masked(19)}\nDiller\nİngilizce (C1)");
    }

    [Fact]
    public void AC4_L2_a_personal_details_block_keeps_its_twelve_line_cap()
    {
        // Decision (fix round 5): a personal-details or contact block keeps 12 lines. Its values carry their own labels or
        // shapes (masked past the cap by the label, e-mail, phone, link and address rules), and it usually opens the CV, so
        // an uncapped block would mask the whole CV after an unlisted heading.
        string text = "Personal details\n" + string.Join('\n', Enumerable.Range(1, 12).Select(i => $"Detail line {i}")) + $"\n{Evidence}\nNationality: Irish";

        Mask(text).ShouldBe($"Personal details\n{Masked(12)}\n{Evidence}\n{EvidenceRedactor.PersonalDetailMarker}");
    }

    // ---- I-4: '&' without spaces ----

    [Theory]
    [InlineData("Courses&Seminars")]
    [InlineData("Kurs&Seminerler")]
    [InlineData("Hobiler&İlgi Alanları")]
    [InlineData("Ödül&Başarılar")]
    [InlineData("COURSES&SEMINARS:")]
    [InlineData("Courses &Seminars")]
    [InlineData("Courses& Seminars")]
    public void AC4_I4_a_listed_heading_written_with_an_ampersand_without_spaces_ends_a_references_block(string heading)
    {
        Mask($"References\nElif Demirtaş\n{heading}\n{Evidence}").ShouldBe($"References\n[personal detail]\n{heading}\n{Evidence}");
    }

    [Fact]
    public void AC4_I4_an_ampersand_inside_a_referee_line_does_not_end_a_references_block()
    {
        Mask("References\nElif Demirtaş\nMarks&Spencer Training\nCan Ertürk").ShouldBe("References\n" + Masked(3));
    }

    // ---- I-2: the accepted over-masking of visa and disability values, pinned as documented ----

    [Theory]
    [InlineData("Visa until 2025")]
    [InlineData("Vize 2026'ya kadar")]
    [InlineData("Engelli 12")]
    public void AC4_I2_a_short_line_reading_as_a_visa_validity_or_a_disability_degree_is_masked_accepted_over_masking(string line)
    {
        // docs/security.md, Accepted over-masking: a job at a company named Visa until 2025, or a project for twelve
        // disabled people written tersely, reads exactly as a personal detail and is masked.
        Mask(line).ShouldBe(EvidenceRedactor.PersonalDetailMarker);
    }
}
