using AnewHr.Application.Features.CandidateCvs;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-4, fix round 7 (R-06; VERIFY round 5 R5-F1, R5-F2; review round 7 Low-1, Low-2, Info-2): a job's
/// references label ends at a structural end (a line with a work-date range, a listed heading, or 5 lines), not at a
/// line count of 12; a references label with its value on the same line masks the value; a personal heading nested in a
/// references block keeps it uncapped; and the suffix normalisation removes at most one suffix, never below 3 letters.
/// </summary>
public sealed class EvidenceRedactorRound7Tests
{
    private const string Marker = EvidenceRedactor.PersonalDetailMarker;

    private static readonly CvIdentity Ayse = new(SyntheticCvs.Ayse.FullName, SyntheticCvs.Ayse.Email, SyntheticCvs.Ayse.Phone);

    private static string Mask(string text) => EvidenceRedactor.RedactText(text, Ayse);

    private static string Masked(int lines) => string.Join('\n', Enumerable.Repeat(Marker, lines));

    // ---- VERIFY R5-F2: the job label's block ends at the next job's work-date range ----

    /// <summary>The (c′) shape of VERIFY round 5 (synthetic people, companies and fiction-range phones), as the DOCX reads.</summary>
    private const string Arda =
        "Arda Yelkovanlı\n"
        + "Tedarik Zinciri Planlama Uzmanı\n"
        + "arda.yelkovanli@example.test · 0500 436 90 12 · Bornova / İzmir\n"
        + "Özet\n"
        + "Gıda ve otomotiv yan sanayinde 10 yıllık tedarik zinciri planlama deneyimim var.\n"
        + "İş Deneyimi\n"
        + "Gediz Ovası Gıda San. A.Ş. — Tedarik Zinciri Planlama Uzmanı\tNisan 2021 – Günümüz\n"
        + "• Talep tahmin doğruluğunu %68’den %84’e çıkardım; stok devir hızı yılda 7,1’den 9,4’e yükseldi.\n"
        + "• Aylık S&OP toplantılarını kurdum ve satış, üretim ve finans arasında tek bir plan üzerinde uzlaşma sağladım.\n"
        + "Referans:\n"
        + "Nurhan Kozalaklı\n"
        + "Planlama Müdürü\n"
        + "0500 829 64 70\n"
        + "Egeport Otomotiv Yan Sanayi A.Ş. — Malzeme Planlama Uzmanı\tMart 2017 – Mart 2021\n"
        + "• MRP parametrelerini 3.200 malzeme için yeniden düzenledim; hat duruşlarına yol açan malzeme eksikleri %60 azaldı.\n"
        + "• Tedarikçi teslimat performansı karnesini hazırladım; zamanında teslim oranı %88’den %96’ya çıktı.\n"
        + "Körfez Lojistik Ltd. Şti. — Stok Kontrol Uzmanı\tTemmuz 2014 – Şubat 2017\n"
        + "• Dönemsel sayım yerine döngüsel sayıma geçtim; stok farkları yıllık %2,3’ten %0,4’e indi.\n"
        + "Eğitim\n"
        + "Dokuz Kıyı Üniversitesi — Endüstri Mühendisliği (Lisans), 2009 – 2014\n"
        + "REFERANSLAR\n"
        + "Nurhan Kozalaklı\nPlanlama Müdürü\nGediz Ovası Gıda San. A.Ş.\n0500 829 64 70\n"
        + "Tayfun Bağlarbaşı\nFabrika Müdürü\nEgeport Otomotiv Yan Sanayi A.Ş.\ntayfun.baglarbasi@example.test\n"
        + "Sibel Çamlıyamaç\nSatın Alma Müdürü\nEgeport Otomotiv Yan Sanayi A.Ş.\n0500 377 21 45\n"
        + "Hakan Dereağzı\nDepo Operasyon Şefi\nKörfez Lojistik Ltd. Şti.\n0500 664 08 93\n"
        + "Prof. Dr. Gülsüm Ilgaztepe\nÖğretim Üyesi, Endüstri Mühendisliği Bölümü\nDokuz Kıyı Üniversitesi\ngulsum.ilgaztepe@example.test\n"
        + "Yabancı Diller\n"
        + "İngilizce — İleri (C1) · Almanca — Orta (B1)\n"
        + "Sertifikalar\n"
        + "Tedarik Zinciri Profesyoneli Sertifikası (2020) · Yalın Altı Sigma Yeşil Kuşak (2018)";

    [Fact]
    public void AC4_R5F2_the_c_prime_cv_keeps_both_later_employers_their_dates_and_achievements()
    {
        var identity = new CvIdentity("Arda Yelkovanlı", "arda.yelkovanli@example.test", "0500 436 90 12");

        string masked = EvidenceRedactor.RedactText(Arda, identity);

        masked.ShouldContain(
            "Referans:\n" + Masked(3) + "\n"
            + "Egeport Otomotiv Yan Sanayi A.Ş. — Malzeme Planlama Uzmanı\tMart 2017 – Mart 2021\n"
            + "• MRP parametrelerini 3.200 malzeme için yeniden düzenledim; hat duruşlarına yol açan malzeme eksikleri %60 azaldı.\n"
            + "• Tedarikçi teslimat performansı karnesini hazırladım; zamanında teslim oranı %88’den %96’ya çıktı.\n"
            + "Körfez Lojistik Ltd. Şti. — Stok Kontrol Uzmanı\tTemmuz 2014 – Şubat 2017\n"
            + "• Dönemsel sayım yerine döngüsel sayıma geçtim; stok farkları yıllık %2,3’ten %0,4’e indi.\n"
            + "Eğitim\n"
            + "Dokuz Kıyı Üniversitesi — Endüstri Mühendisliği (Lisans), 2009 – 2014\n"
            + "REFERANSLAR\n" + Masked(20) + "\n"
            + "Yabancı Diller\n");
        foreach (string referee in new[] { "Nurhan", "Kozalaklı", "Planlama Müdürü", "829", "Tayfun", "Sibel", "Hakan", "Gülsüm", "Fabrika Müdürü" })
        {
            masked.ShouldNotContain(referee);
        }
    }

    /// <summary>The work-date range shapes that end a job label's block: the line itself is the next job and is kept.</summary>
    [Theory]
    [InlineData("Egeport Otomotiv A.Ş. — Planlama Uzmanı, 2017 – 2021")]
    [InlineData("Egeport Otomotiv A.Ş. — Planlama Uzmanı (2017-2021)")]
    [InlineData("Egeport Otomotiv A.Ş. — Planlama Uzmanı, 2017 — 2021")]
    [InlineData("Egeport Otomotiv A.Ş.\tMart 2017 – Mart 2021")]
    [InlineData("Egeport Otomotiv A.Ş.\tMart 2017 – Halen")]
    [InlineData("Egeport Otomotiv A.Ş.\tNisan 2021 – Günümüz")]
    [InlineData("Egeport Otomotiv A.Ş., 2021 – devam ediyor")]
    [InlineData("Egeport Otomotiv A.Ş., 03/2017 – 03/2021")]
    [InlineData("Platform engineer, Northwind Ltd, Jan 2019 – Present")]
    [InlineData("Platform engineer, Northwind Ltd, 2019 – present")]
    [InlineData("Platform engineer, Northwind Ltd, September 2015 to March 2019")]
    [InlineData("Platform engineer, Northwind Ltd · 2019 – current")]
    public void AC4_R5F2_a_job_label_block_ends_at_the_next_line_with_a_work_date_range(string job)
    {
        foreach ((string section, string label) in new[] { ("İş Deneyimi", "Referans:"), ("Work Experience", "Reference:"), ("Deneyim", "Referee:") })
        {
            string text = $"{section}\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\n{label}\nMert Yalçınkaya\nFinans Müdürü\n{job}\nAylık kapanış raporlarını hazırladım.";

            Mask(text).ShouldBe($"{section}\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\n{label}\n{Masked(2)}\n{job}\nAylık kapanış raporlarını hazırladım.");
        }
    }

    [Fact]
    public void AC4_R5F2_a_job_label_block_ends_after_five_lines()
    {
        string tail = string.Join('\n', Enumerable.Range(1, 4).Select(i => $"Aylık kapanış raporu hazırlığı, adım {i}"));
        string text = $"İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferans:\nMert Yalçınkaya\nFinans Müdürü\nEge Lojistik A.Ş.\nmert.yalcinkaya\nAnkara\n{tail}";

        Mask(text).ShouldBe($"İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferans:\n{Masked(5)}\n{tail}");
    }

    [Fact]
    public void AC4_R5F2_a_job_label_block_ends_at_a_listed_heading()
    {
        string text = "İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferans:\nMert Yalçınkaya\nEğitim\nAnkara Üniversitesi, İşletme";

        Mask(text).ShouldBe($"İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferans:\n{Marker}\nEğitim\nAnkara Üniversitesi, İşletme");
    }

    [Fact]
    public void AC4_R5F2_a_second_job_label_after_the_next_job_opens_its_own_block()
    {
        string text = "İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferans:\nMert Yalçınkaya\n"
            + "Muhasebe Yetkilisi, Kuzey Gıda A.Ş. (2014 – 2018)\nReferans:\nDeniz Karaburun\n0500 111 22 33\n"
            + "Muhasebe Elemanı, Batı Tekstil A.Ş. (2011 – 2014)";

        Mask(text).ShouldBe("İş Deneyimi\nMuhasebe Uzmanı, Ege Lojistik A.Ş. (2018 – 2023)\nReferans:\n" + Marker + "\n"
            + "Muhasebe Yetkilisi, Kuzey Gıda A.Ş. (2014 – 2018)\nReferans:\n" + Masked(2) + "\n"
            + "Muhasebe Elemanı, Batı Tekstil A.Ş. (2011 – 2014)");
    }

    [Fact]
    public void AC4_R5F2_a_date_range_does_not_end_a_section_level_references_block()
    {
        // Only a job's label ends at a date range: a referee's tenure inside a references section stays masked.
        string text = "References\nMert Yalçınkaya\nFinance Director, Ege Lojistik (2018 – 2023)\nDeniz Karaburun\nHead of Audit, 2015 – present";

        Mask(text).ShouldBe("References\n" + Masked(4));
    }

    // ---- VERIFY R5-F1: a references label with its value on the same line ----

    [Theory]
    [InlineData("Referans: Nurhan Kozalaklı — Planlama Müdürü, 0500 829 64 70", "Referans:")]
    [InlineData("Referans : Nurhan Kozalaklı, Planlama Müdürü", "Referans :")]
    [InlineData("REFERANS: Nurhan Kozalaklı", "REFERANS:")]
    [InlineData("Referanslar: Nurhan Kozalaklı (Planlama Müdürü), Tayfun Bağlarbaşı (Fabrika Müdürü)", "Referanslar:")]
    [InlineData("• Referans: Nurhan Kozalaklı", "• Referans:")]
    [InlineData("Reference: Mark Ellery, Head of Operations at Kestrelmoor Rail Ltd", "Reference:")]
    [InlineData("Referee: Mark Ellery — Head of Operations, +44 20 7946 0101", "Referee:")]
    [InlineData("References: Mark Ellery (Kestrelmoor Rail), Jo Penhallow (Northwind)", "References:")]
    public void AC4_R5F1_a_references_label_with_its_value_on_the_line_masks_the_value(string line, string label)
    {
        Mask(line).ShouldBe($"{label} {Marker}");
        Mask($"İş Deneyimi\nPlanlama Uzmanı, Gediz Ovası Gıda (2021 – 2024)\n{line}\nEgeport Otomotiv A.Ş. (2017 – 2021)")
            .ShouldBe($"İş Deneyimi\nPlanlama Uzmanı, Gediz Ovası Gıda (2021 – 2024)\n{label} {Marker}\nEgeport Otomotiv A.Ş. (2017 – 2021)");
    }

    [Theory]
    [InlineData("References: available on request")]
    [InlineData("Referanslar: İstenildiğinde sunulacaktır.")]
    [InlineData("Reference letters from two former managers")]
    [InlineData("Referans projeler: Gediz Ovası depo otomasyonu")]
    public void AC4_R5F1_a_line_that_is_no_references_label_with_a_value_stays(string line)
    {
        Mask(line).ShouldBe(line);
    }

    // ---- Review round 7 Low-1: a personal heading nested in an uncapped references block ----

    [Theory]
    [InlineData("Contact:")]
    [InlineData("Contact")]
    [InlineData("İletişim:")]
    [InlineData("Personal Details")]
    public void AC4_L1_a_personal_heading_inside_a_references_block_keeps_it_uncapped(string heading)
    {
        string referees = string.Join('\n', Enumerable.Range(1, 14).Select(i => $"Referee line {i} of the block"));

        Mask($"References\nMark Ellery\n{heading}\n{referees}").ShouldBe($"References\n{Marker}\n{heading}\n{Masked(14)}");
    }

    // ---- Review round 7 Low-2 (accepted residual, pinned): a singular `Reference:` heading after the last job ----

    [Fact]
    public void AC4_L2_residual_a_singular_reference_heading_directly_after_the_last_job_is_read_as_a_job_label()
    {
        // Documented in docs/security.md: the heading is read as the job's label, so its block ends after 5 lines and the
        // referees after that are kept (their phones and e-mails still masked by their own rules).
        string text = "Work Experience\nPlatform engineer, Northwind (2019 – 2024)\nReference:\n"
            + "Mark Ellery\nHead of Operations\nKestrelmoor Rail Ltd\n+44 20 7946 0101\n"
            + "Jo Penhallow\nEngineering Manager\nNorthwind Ltd\n+44 20 7946 0102";

        Mask(text).ShouldBe("Work Experience\nPlatform engineer, Northwind (2019 – 2024)\nReference:\n" + Masked(5) + "\n"
            + "Engineering Manager\nNorthwind Ltd\n" + EvidenceRedactor.PhoneMarker);
    }

    // ---- Review round 7 Info-2: SuffixForms bounds, each proven by a planted change ----

    /// <summary>Every listed suffix after short stems (1 to 3 letters, consonant and vowel endings) and after listed keys.</summary>
    public static TheoryData<string> SuffixCorpus()
    {
        string[] stems = ["a", "e", "k", "s", "el", "ok", "is", "ev", "ab", "kas", "dil", "ses", "bus", "deneyim", "egitim bilgi", "experience"];
        var data = new TheoryData<string>();
        foreach (string stem in stems)
        {
            foreach (string suffix in EvidenceRedactor.SuffixList)
            {
                data.Add(stem + suffix);
                data.Add(stem + suffix + suffix);
            }
        }

        foreach (string key in new[] { "deneyimlerim", "is deneyimlerimiz", "sertifikalarim", "experiences", "egitim bilgilerim", "kurslarimizlar" })
        {
            data.Add(key);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(SuffixCorpus))]
    public void Info2_suffix_forms_never_leave_a_stem_shorter_than_three_letters(string key)
    {
        foreach (string form in EvidenceRedactor.SuffixForms(key).Skip(1))
        {
            string word = form[(form.LastIndexOf(' ') + 1)..];
            word.Length.ShouldBeGreaterThanOrEqualTo(3, $"{key} → {form}");
        }
    }

    [Theory]
    [MemberData(nameof(SuffixCorpus))]
    public void Info2_suffix_forms_remove_at_most_one_listed_suffix(string key)
    {
        EvidenceRedactor.SuffixForms(key).First().ShouldBe(key);
        foreach (string form in EvidenceRedactor.SuffixForms(key).Skip(1))
        {
            key.ShouldStartWith(form);
            EvidenceRedactor.SuffixList.ShouldContain(key[form.Length..], $"{key} → {form}");
        }
    }

    [Fact]
    public void Info2_suffix_forms_of_a_doubled_suffix_remove_only_the_last_one()
    {
        EvidenceRedactor.SuffixForms("deneyimlerlerim").ShouldNotContain("deneyim");
        EvidenceRedactor.SuffixForms("eller").ShouldBe(["eller"]);
    }
}
