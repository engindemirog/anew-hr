using AnewHr.Application.Common.Documents;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Infrastructure.Documents;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-4, fix round 1 (review H-1, L-1, I-4; VERIFY F2, F3): the shapes VERIFY round 1 found in clear are masked —
/// a personal-details table, labels above their values, rows aligned with spaces, labels without a separator, national
/// ids, unlabelled birth dates in the header, name variants, handles without <c>@</c>, name-bearing domains and a phone
/// split across a line — while employers, schools, skills and work dates stay verbatim.
/// </summary>
public sealed class EvidenceRedactorLeakTests
{
    private static readonly CvIdentity Ayse = new(SyntheticCvs.Ayse.FullName, SyntheticCvs.Ayse.Email, SyntheticCvs.Ayse.Phone);
    private static readonly CvIdentity Oliver = new(SyntheticCvs.Oliver.FullName, SyntheticCvs.Oliver.Email, SyntheticCvs.Oliver.Phone);
    private static readonly CvIdentity Isik = new(SyntheticCvs.Isik.FullName, SyntheticCvs.Isik.Email, SyntheticCvs.Isik.Phone);
    private static readonly CvIdentity Grace = new("Grace Holloway", "grace.h@example.test", "+44 20 7946 0101");

    private static string Mask(string text, CvIdentity? identity = null) => EvidenceRedactor.RedactText(text, identity ?? Ayse);

    private static string MaskedText(byte[] file, CvIdentity identity)
    {
        CvExtraction read = new CvTextExtractor(CvLimits.Default, new FakeTimeProvider()).Extract(file);
        return string.Join('\n', EvidenceRedactor.Redact(read.Sections, identity).Select(s => s.Text));
    }

    // ---- Labels without a separator, on short lines or segments ----

    [Theory]
    [InlineData("Age 34")]
    [InlineData("DOB 1988-05-21")]
    [InlineData("Dob 14/03/1991")]
    [InlineData("Born 1991")]
    [InlineData("Born in Sheffield, 1991 · Age 34")]
    [InlineData("TCKN 10000000146")]
    [InlineData("TC 10000000146")]
    [InlineData("Kimlik Numarası 10000000146")]
    [InlineData("T.C. Kimlik Numarası: 10000000146")]
    [InlineData("D. Tarihi 01.02.1990")]
    [InlineData("D.Tarihi: 01.02.1990")]
    [InlineData("Doğ. Tarihi 01.02.1990")]
    [InlineData("Yaşı 34")]
    [InlineData("Pronouns: he/him")]
    [InlineData("Pronouns she/her")]
    [InlineData("Baba Adı: Kemal · Anne Adı: Sevgi")]
    [InlineData("Father's name: Peter")]
    [InlineData("Mother’s name Anne")]
    [InlineData("Sigara kullanımı: Hayır")]
    [InlineData("Sigara Hayır")]
    [InlineData("Smoking: No")]
    [InlineData("Medeni Hali Evli")]
    [InlineData("Medeni Durumu   Bekar")]
    [InlineData("Marital status Single")]
    [InlineData("Visa status: H-1B")]
    [InlineData("Nationality Irish")]
    [InlineData("Uyruk T.C.")]
    [InlineData("Askerlik Tamamlandı")]
    [InlineData("Military service None")]
    [InlineData("Ehliyet B")]
    [InlineData("Sürücü Belgesi B sınıfı")]
    [InlineData("Driving licence Full")]
    [InlineData("Din Belirtilmedi")]
    [InlineData("Religion None")]
    [InlineData("Sağlık İyi")]
    [InlineData("Health Good")]
    [InlineData("Engellilik Yok")]
    [InlineData("Disability None")]
    [InlineData("Kan Grubu A Rh+")]
    [InlineData("Blood type O+")]
    [InlineData("Cinsiyet Kadın")]
    [InlineData("Gender Female")]
    [InlineData("Doğum Yeri Trabzon")]
    [InlineData("Place of birth Leeds")]
    [InlineData("Doğum Tarihi\t01.02.1990")]
    [InlineData("Diller\tİngilizce\tCinsiyet\tKadın")]
    public void AC4_F3_a_personal_detail_without_a_separator_masks_its_line(string line) => Mask(line).ShouldBe("[personal detail]");

    [Theory]
    [InlineData("Health tech platform for 2 million patients")]
    [InlineData("Born to build: hackathon winner")]
    [InlineData("Experience with GitHub Actions, Docker and Terraform.")]
    [InlineData("Diller\tİngilizce (C1), Almanca (B1)")]
    [InlineData("Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)")]
    [InlineData("Order 12345678901 shipped")]
    public void AC4_F3_evidence_that_resembles_a_label_or_an_id_stays(string line) => Mask(line).ShouldBe(line);

    // ---- Labels above their values ----

    [Fact]
    public void AC4_F2_a_label_alone_on_its_line_masks_the_next_non_empty_line_as_its_value()
    {
        Mask("Doğum Tarihi\n\n01.02.1990\nCinsiyet:\nKadın\nDENEYİM\nMavi Liman Lojistik A.Ş.")
            .ShouldBe("[personal detail]\n\n[personal detail]\n[personal detail]\n[personal detail]\nDENEYİM\nMavi Liman Lojistik A.Ş.");
    }

    // ---- Personal block and header ----

    [Fact]
    public void AC4_F2_every_line_under_a_personal_details_heading_is_masked_until_the_next_heading()
    {
        Mask("Kişisel Bilgiler\nTrabzon, 1990\nErkek · Bekar\nDeneyim\nKuzey Rüzgârı Yazılım A.Ş. (2018 – 2023)", Isik)
            .ShouldBe("Kişisel Bilgiler\n[personal detail]\n[personal detail]\nDeneyim\nKuzey Rüzgârı Yazılım A.Ş. (2018 – 2023)");
    }

    [Theory]
    [InlineData("01.02.1990 · Kadıköy / İstanbul")]
    [InlineData("21 May 1988, London")]
    [InlineData("14 Mart 1991")]
    [InlineData("1988-05-21")]
    public void AC4_F3_a_full_date_standing_alone_in_the_cv_header_masks_its_line(string line)
    {
        Mask($"AYŞE NUR YILMAZ\n{line}\nDENEYİM\nMavi Liman (01.02.2020 – 31.12.2022)").ShouldBe("[name] [name] [name]\n[personal detail]\nDENEYİM\nMavi Liman (01.02.2020 – 31.12.2022)");
    }

    [Fact]
    public void AC4_a_full_date_after_the_header_and_a_date_range_in_it_stay_decided_and_documented()
    {
        // Decision (fix round 1): a full date is a birth date only in the header (before the first section heading, at
        // most 15 lines) or under a personal-details heading, and not as part of a range; employment dates stay.
        Mask("01.02.2020 - 31.12.2022\nDENEYİM\nBaşlangıç 01.02.2020").ShouldBe("01.02.2020 - 31.12.2022\nDENEYİM\nBaşlangıç 01.02.2020");
    }

    // ---- National ids ----

    [Theory]
    [InlineData("Ref QQ 12 34 56 C", "Ref [personal detail]")]
    [InlineData("NI QQ123456C.", "NI [personal detail].")]
    [InlineData("Kimlik 10000000146 olarak kayıtlı", "Kimlik [personal detail] olarak kayıtlı")]
    public void AC4_F3_national_ids_are_masked_anywhere(string line, string masked) => Mask(line).ShouldBe(masked);

    [Theory]
    [InlineData("10000000147")]
    [InlineData("98765432109")]
    public void AC4_eleven_digits_that_fail_the_national_id_checksum_stay(string digits) => Mask($"Invoice {digits}").ShouldBe($"Invoice {digits}");

    // ---- Name variants ----

    [Theory]
    [InlineData("AYŞENUR YILMAZ", "[name] [name]")]
    [InlineData("Aysenur Yilmaz", "[name] [name]")]
    [InlineData("A Y Ş E  N U R  Y I L M A Z", "[name]  [name]  [name]")]
    [InlineData("ﬁnance lead Ａｙｓｅ", "ﬁnance lead [name]")]
    public void AC4_F3_L1_I4_joined_letter_spaced_and_compatibility_forms_of_the_name_are_masked(string line, string masked) => Mask(line).ShouldBe(masked);

    [Fact]
    public void AC4_F3_a_middle_initial_between_the_recorded_names_is_masked()
    {
        Mask("Oliver J. Brennan-Hartley", Oliver).ShouldBe("[name] [name] [name]-[name]");
    }

    [Theory]
    [InlineData("Grace Holloway (née Carter)", "[name] [name] (née [name])")]
    [InlineData("Kızlık soyadı: Demirtaş", "Kızlık soyadı: [name]")]
    [InlineData("maiden name Carter", "maiden name [name]")]
    public void AC4_F3_a_maiden_name_is_masked(string line, string masked) => Mask(line, Grace).ShouldBe(masked);

    // ---- Handles and domains ----

    [Theory]
    [InlineData("Instagram: aysenur.y", "Instagram: [link]")]
    [InlineData("Skype: live:oliver.bh_1991", "Skype: [link]")]
    [InlineData("Twitter/X: olly_b · GitHub: obh-dev · LinkedIn: oliver-bh", "Twitter/X: [link] · GitHub: [link] · LinkedIn: [link]")]
    [InlineData("skype olly_b", "skype [link]")]
    public void AC4_F3_a_handle_after_a_platform_label_is_masked_without_an_at_sign(string line, string masked) => Mask(line, Oliver).ShouldBe(masked);

    [Theory]
    [InlineData("brennanhartley.co.uk", "[link]")]
    [InlineData("Portfolio: Brennan-Hartley.co.uk", "Portfolio: [link]")]
    [InlineData("oliver-portfolio.com.tr and northwind.co.uk", "[link] and [link]")]
    public void AC4_F3_domains_with_a_two_part_ending_are_links(string line, string masked) => Mask(line, Oliver).ShouldBe(masked);

    // ---- Phones ----

    [Fact]
    public void AC4_F3_a_phone_split_across_a_line_break_is_masked_on_both_lines()
    {
        Mask("Referans telefonu: 0 532 987 65\n43\nDENEYİM").ShouldBe("Referans telefonu: [phone]\n[phone]\nDENEYİM");
    }

    [Fact]
    public void AC4_F3_a_landline_in_brackets_is_masked_whole()
    {
        Mask("Home: (020) 7946 1234", Oliver).ShouldBe("Home: [phone]");
    }

    // ---- Statements of family status (partial: prose stays a documented residual) ----

    [Theory]
    [InlineData("Mother of two; returned from parental leave in 2023.")]
    [InlineData("1993 Trabzon doğumluyum, evliyim ve bir çocuk annesiyim")]
    public void AC4_F3_plain_statements_of_family_status_mask_their_line(string line) => Mask(line).ShouldBe("[personal detail]");

    // ---- The fixtures, read from PDF and DOCX and masked ----

    [Fact]
    public void AC4_F2_F3_the_turkish_pdf_leaks_of_verify_round_1_are_masked_and_its_evidence_stays()
    {
        string masked = MaskedText(SyntheticLeakCvs.TurkishPdf(), Ayse);

        foreach (string leak in new[] { "AYŞENUR", "YILMAZ", "Kadıköy", SyntheticLeakCvs.NationalId, "01.02.1990", "aysenur.y", "Kemal", "Sevgi", "Hayır", "987", " 43", "Trabzon", "Kadın", "Evli", "Muaf", "T.C.", "Bekar", "34", "Rh+", "Belirtilmedi", "İyi", "Yok", "Tamamlandı", "B sınıfı" })
        {
            masked.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        masked.ShouldContain("Mavi Liman Lojistik A.Ş. – Kıdemli Muhasebe Uzmanı (03.2019 – Günümüz)", Case.Sensitive);
        masked.ShouldContain("Aylık kapanış süresini 5 günden 3 güne indirdim.", Case.Sensitive);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AC4_F2_the_personal_details_table_of_a_turkish_docx_is_masked_with_or_without_its_heading(bool heading)
    {
        string masked = MaskedText(heading ? SyntheticLeakCvs.TurkishTableDocx() : SyntheticLeakCvs.TurkishHeadlessTableDocx(), Isik);

        // A referee's name in a table row is caught under the heading (the personal block); without it, it is the residual
        // of referees' names (docs/security.md, File uploads).
        string[] leaks = heading
            ? ["01.02.1990", "Trabzon", "Erkek", "Bekar", "Tamamlandı", SyntheticLeakCvs.NationalId, "Selin", "Aksoy"]
            : ["01.02.1990", "Trabzon", "Erkek", "Bekar", "Tamamlandı", SyntheticLeakCvs.NationalId];
        foreach (string leak in leaks)
        {
            masked.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        masked.ShouldContain("Kuzey Rüzgârı Yazılım A.Ş. – Kıdemli Geliştirici (2018 – 2023)", Case.Sensitive);
    }

    [Fact]
    public void AC4_F3_the_english_pdf_leaks_of_verify_round_1_are_masked_and_its_evidence_stays()
    {
        string masked = MaskedText(SyntheticLeakCvs.EnglishPdf(), Oliver);

        foreach (string leak in new[] { "Oliver", "J.", "brennanhartley", "live:", "olly_b", "obh-dev", "oliver-bh", "Sheffield", "QQ 12", "he/him", "7946", "Leeds", "Female", "Married", "Irish", "Tier 2", "Peter", "Anne", "O+", "14/03/1991", "14.03.1991" })
        {
            masked.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        masked.ShouldContain("Northwind Analytics Ltd. – Data Engineer (2019 – 2024)", Case.Sensitive);
        masked.ShouldContain("Experience with GitHub Actions, Docker and Terraform.", Case.Sensitive);
        masked.ShouldContain("Home: [phone]", Case.Sensitive);
    }

    [Fact]
    public void AC4_F3_the_english_docx_leaks_of_verify_round_1_are_masked_and_its_evidence_stays()
    {
        string masked = MaskedText(SyntheticLeakCvs.EnglishDocx(), Grace);

        foreach (string leak in new[] { "Grace", "Holloway", "Carter", "1988", "she/her", "H-1B", "Mother of two", "Female", "Irish", "21 May" })
        {
            masked.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        masked.ShouldContain("Brightfield Retail Group – Product Analyst (2016 – 2023)", Case.Sensitive);
        masked.ShouldContain("Designed the pricing dashboard used by 40 store managers.", Case.Sensitive);
        masked.ShouldContain("Languages\tEnglish, Spanish", Case.Sensitive);
    }

    [Fact]
    public void AC4_masking_the_leak_fixtures_twice_gives_identical_text()
    {
        CvExtraction read = new CvTextExtractor(CvLimits.Default, new FakeTimeProvider()).Extract(SyntheticLeakCvs.TurkishPdf());
        IReadOnlyList<CvSection> first = EvidenceRedactor.Redact(read.Sections, Ayse);

        EvidenceRedactor.Redact(read.Sections, Ayse).ShouldBe(first);
        EvidenceRedactor.Redact(first, Ayse).ShouldBe(first);
    }
}
