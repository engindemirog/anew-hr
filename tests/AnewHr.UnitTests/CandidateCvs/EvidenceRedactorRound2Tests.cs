using System.Reflection;
using System.Text.RegularExpressions;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Infrastructure.Documents;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using AnewHr.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.CandidateCvs;

/// <summary>
/// Spec 0015, AC-4, fix round 2: the masked text is the product's evidence, so precision counts as much as recall — a rule
/// masks only text shaped like a personal detail. Every over-masking example of VERIFY round 2 (R2-F1) and of review L-1
/// is a "stays" case; every leak of VERIFY round 2 (R2-F2 … R2-F5) and review I-3 a "masked" case; the maiden-name trigger
/// is a whole word (review M-2); the rules run in linear time under a time limit (review M-3). The class runs alone (B-144):
/// its timing cases compare milliseconds, which other tests of the assembly running beside them would distort.
/// </summary>
[Collection(RedactorTimingCollection.Name)]
public sealed class EvidenceRedactorRound2Tests
{
    private static readonly CvIdentity Ayse = new(SyntheticCvs.Ayse.FullName, SyntheticCvs.Ayse.Email, SyntheticCvs.Ayse.Phone);
    private static readonly CvIdentity Cal = new("Cal Pritchard", "cal.p@example.test", "+44 7700 900111");
    private static readonly CvIdentity Grace = new("Grace Holloway", "grace.h@example.test", "+44 20 7946 0101");

    private static string Mask(string text, CvIdentity? identity = null) => EvidenceRedactor.RedactText(text, identity ?? Ayse);

    // ---- Precision: evidence that resembles a label, an address or a trigger stays (R2-F1, L-1, M-2) ----

    [Theory]
    [InlineData("Gender equality initiative lead")]
    [InlineData("Photo Editor")]
    [InlineData("Health and Safety Officer")]
    [InlineData("Age UK")]
    [InlineData("Sağlık Bakanlığı")]
    [InlineData("Sağlık Bilimleri Üniversitesi")]
    [InlineData("Din Kültürü Öğretmeni")]
    [InlineData("Visa Inc. — Senior Analyst")]
    [InlineData("2019 – 2023\tPhoto Editor\tNorthwind Daily")]
    [InlineData("Sağlık | Finans | Perakende")]
    [InlineData("Visa settlement integration")]
    [InlineData("Health checks and canaries")]
    [InlineData("Sağlık sektörü işe alımları")]
    [InlineData("Yaş meyve ihracatı birimi")]
    [InlineData("Smoking cessation app")]
    [InlineData("Military Logistics Officer")]
    [InlineData("Disability inclusion lead")]
    [InlineData("Licence compliance audits")]
    [InlineData("Born to build: hackathon winner")]
    public void AC4_R2F1_L1_a_line_starting_with_a_label_word_but_no_value_stays(string line) => Mask(line).ShouldBe(line);

    [Theory]
    [InlineData("Led the platform road map for 40 engineers")]
    [InlineData("University of St. Andrews — BSc Computer Science, 2009 – 2013.")]
    [InlineData("Bilgi İşlem Daire Başkanlığı — Uzman Yardımcısı")]
    [InlineData("ISO 27001 Lead Auditor (2022) · Certified Kubernetes Administrator (2021)")]
    [InlineData("ISO 27001 Baş Denetçi eğitimini tamamladım (2019).")]
    [InlineData("ISO/IEC 27001 Lead Implementer")]
    [InlineData("Ran 3 road safety campaigns")]
    [InlineData("Set up CI/CD.")]
    [InlineData("APT detection rules for the SOC")]
    [InlineData("Served 12000 Customers a month")]
    public void AC4_R2F1_an_address_word_or_a_number_outside_an_address_shape_stays(string line) => Mask(line).ShouldBe(line);

    [Theory]
    [InlineData("Analysed what the team needed most")]
    [InlineData("Needs analysis for 3 departments")]
    [InlineData("Ran the Needham Market branch")]
    [InlineData("Found the needle in the logs")]
    [InlineData("We need data")]
    public void AC4_M2_need_and_its_kin_are_not_a_maiden_name_trigger(string line) => Mask(line, Grace).ShouldBe(line);

    [Theory]
    [InlineData("Grace Holloway (née Carter)", "[name] [name] (née [name])")]
    [InlineData("Kızlık soyadı: Demirtaş", "Kızlık soyadı: [name]")]
    [InlineData("maiden name Carter", "maiden name [name]")]
    [InlineData("Grace Holloway, nee Carter", "[name] [name], nee [name]")]
    public void AC4_M2_a_maiden_name_is_still_masked(string line, string masked) => Mask(line, Grace).ShouldBe(masked);

    [Fact]
    public void AC4_R2F1_a_personal_block_ends_at_a_heading_like_line_it_does_not_know()
    {
        Mask("Personal details\nGender: Female\nIrish\nOpen-source contributions\nMaintainer of kube-drain-guard, a Kubernetes operator\nContributor to Northwind charts 2020 – 2023")
            .ShouldBe("Personal details\n[personal detail]\n[personal detail]\nOpen-source contributions\nMaintainer of kube-drain-guard, a Kubernetes operator\nContributor to Northwind charts 2020 – 2023");
        Mask("KİŞİSEL BİLGİLER\nCinsiyet: Kadın\nTrabzon\nGÖNÜLLÜ ÇALIŞMALAR VE KATKILAR\nKızılay gençlik kolu, 2015 – 2018")
            .ShouldBe("KİŞİSEL BİLGİLER\n[personal detail]\n[personal detail]\nGÖNÜLLÜ ÇALIŞMALAR VE KATKILAR\nKızılay gençlik kolu, 2015 – 2018");
    }

    [Fact]
    public void AC4_R2F1_a_value_line_or_a_referee_in_a_personal_block_does_not_end_it()
    {
        Mask("References\nSelin Aksoy\nErkek · Bekar\nT.C.\nDeneyim\nMavi Liman (2019 – 2024)")
            .ShouldBe("References\n[personal detail]\n[personal detail]\n[personal detail]\nDeneyim\nMavi Liman (2019 – 2024)");
    }

    [Theory]
    [InlineData(
        "Led the Thistledown redesign; retention rose from 79% to 92%. Mother of two. Mentored 6 analysts.",
        "Led the Thistledown redesign; retention rose from 79% to 92%. [personal detail] Mentored 6 analysts.")]
    [InlineData(
        "12 yıllık .NET deneyimi; Mavikaya ekibini yönettim. Evliyim ve iki çocuk babasıyım. Ekip 8 kişiye çıktı.",
        "12 yıllık .NET deneyimi; Mavikaya ekibini yönettim. [personal detail] Ekip 8 kişiye çıktı.")]
    public void AC4_R2F1_a_family_statement_masks_its_sentence_not_the_paragraph(string paragraph, string masked) => Mask(paragraph).ShouldBe(masked);

    // ---- Recall: the leaks of VERIFY round 2 (R2-F2 … R2-F5) and review I-3 ----

    [Fact]
    public void AC4_R2F2_a_label_column_beside_a_value_column_masks_as_many_values_as_labels()
    {
        Mask("Pronouns\nLicence\nhe/him\nFull UK, clean\nEXPERIENCE\nNorthwind Analytics Ltd. – Data Engineer (2019 – 2024)", Cal)
            .ShouldBe("[personal detail]\n[personal detail]\n[personal detail]\n[personal detail]\nEXPERIENCE\nNorthwind Analytics Ltd. – Data Engineer (2019 – 2024)");
    }

    [Theory]
    [InlineData("GitHub kedogruel", "GitHub [link]")]
    [InlineData("GitHub ngriff · Twitter cal_builds", "GitHub [link] · Twitter [link]")]
    [InlineData("instagram aysenur", "instagram [link]")]
    public void AC4_R2F3_a_handle_after_a_platform_name_and_a_space_is_masked(string line, string masked) => Mask(line, Cal).ShouldBe(masked);

    [Theory]
    [InlineData("Experience with GitHub Actions, Docker and Terraform.")]
    [InlineData("Pipelines on GitHub and GitLab")]
    [InlineData("CI on github actions")]
    [InlineData("Published notebooks on Kaggle and Medium")]
    public void AC4_R2F3_a_platform_name_before_ordinary_words_stays(string line) => Mask(line, Cal).ShouldBe(line);

    [Fact]
    public void AC4_R2F4_a_line_wrap_after_a_platform_label_masks_the_handle_on_the_next_line()
    {
        Mask("Twitter:\ncal_builds · Leeds office", Cal).ShouldBe("Twitter:\n[link] · Leeds office");
    }

    [Fact]
    public void AC4_R2F4_a_letter_spaced_name_split_by_a_line_wrap_is_masked_on_both_lines()
    {
        Mask("C A L   P\nR I T C H A R D\nData Engineer", Cal).ShouldBe("[name]   [name]\n[name]\nData Engineer");
    }

    [Theory]
    [InlineData("Ayşe Nur Yılmaz (she/her)", "[name] [name] [name] [personal detail]")]
    [InlineData("Ayşe Yılmaz (he/him)", "[name] [name] [personal detail]")]
    [InlineData("Ayşe Yılmaz (they/them) · Leeds", "[name] [name] [personal detail] · Leeds")]
    [InlineData("Ayşe Yılmaz she/her", "[name] [name] [personal detail]")]
    [InlineData("Ayşe Yılmaz (o/onu)", "[name] [name] [personal detail]")]
    public void AC4_R2F5_unlabelled_pronoun_sets_are_masked(string line, string masked) => Mask(line).ShouldBe(masked);

    [Fact]
    public void AC4_R2F5_a_phone_broken_by_a_line_break_inside_it_is_masked_on_both_lines()
    {
        Mask("Mobile: +1 202 555\n0143\nEXPERIENCE").ShouldBe("Mobile: [phone]\n[phone]\nEXPERIENCE");
    }

    [Fact]
    public void AC4_R2F5_a_whole_phone_followed_by_a_year_on_the_next_line_keeps_the_year()
    {
        Mask("Tel: +1 202 555 0143\n2019 – 2023 Data Analyst").ShouldBe("Tel: [phone]\n2019 – 2023 Data Analyst");
    }

    [Fact]
    public void AC4_I3_a_label_at_the_bottom_of_one_page_masks_the_first_line_of_the_next()
    {
        IReadOnlyList<CvSection> masked = EvidenceRedactor.Redact(
            [new CvSection(1, "Mavi Liman Lojistik A.Ş. (2019 – 2024)\nDoğum Tarihi"), new CvSection(2, "01.02.1990\nDENEYİM\nKuzey Rüzgârı (2015 – 2019)")], Ayse);

        masked[0].Text.ShouldBe("Mavi Liman Lojistik A.Ş. (2019 – 2024)\n[personal detail]");
        masked[1].Text.ShouldBe("[personal detail]\nDENEYİM\nKuzey Rüzgârı (2015 – 2019)");
    }

    [Theory]
    [InlineData("Sağlık\nİyi")]
    [InlineData("Health\nGood")]
    [InlineData("Askerlik\nTecilli")]
    [InlineData("Gender\nFemale")]
    public void AC4_an_ambiguous_label_alone_still_masks_a_value_shaped_next_line(string text) => Mask(text).ShouldBe("[personal detail]\n[personal detail]");

    [Fact]
    public void AC4_an_ambiguous_label_alone_before_ordinary_text_stays()
    {
        Mask("Sağlık\nFinans ve perakende sektörü").ShouldBe("Sağlık\nFinans ve perakende sektörü");
    }

    // ---- The round-2 fixtures, read from PDF and DOCX and masked ----

    [Fact]
    public void AC4_R2_the_english_pdf_masks_every_round_2_leak_and_keeps_its_evidence()
    {
        string masked = MaskedText(SyntheticLeakCvs.EnglishRound2Pdf(), Cal);

        foreach (string leak in new[] { "RITCHARD", "C A L", "they/them", "cal_builds", "ngriff", "he/him", "Full UK", "14/03/1991", "Male", "Irish" })
        {
            masked.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        foreach (string evidence in SyntheticLeakCvs.EnglishRound2Evidence)
        {
            masked.Split('\n').ShouldContain(evidence, $"\"{evidence}\" is evidence");
        }
    }

    [Fact]
    public void AC4_R2_the_turkish_docx_masks_every_round_2_leak_and_keeps_its_evidence()
    {
        string masked = MaskedText(SyntheticLeakCvs.TurkishRound2Docx(), new CvIdentity(SyntheticCvs.Isik.FullName, SyntheticCvs.Isik.Email, SyntheticCvs.Isik.Phone));

        foreach (string leak in new[] { "IŞIK", "ÖZTÜRK", "202 555", "0143", "Erkek", "Trabzon", "Evliyim", "babasıyım" })
        {
            masked.ShouldNotContain(leak, Case.Sensitive, $"\"{leak}\" stays in the masked text");
        }

        foreach (string evidence in SyntheticLeakCvs.TurkishRound2Evidence)
        {
            masked.Split('\n').ShouldContain(evidence, $"\"{evidence}\" is evidence");
        }
    }

    private static string MaskedText(byte[] file, CvIdentity identity)
    {
        CvExtraction read = new CvTextExtractor(CvLimits.Default, new FakeTimeProvider()).Extract(file);
        return string.Join('\n', EvidenceRedactor.Redact(read.Sections, identity).Select(s => s.Text));
    }

    // ---- M-3: linear time, under a time limit ----

    // Each adversarial line, built at a length: n characters of its repeated part.
    private static readonly Dictionary<string, Func<int, string>> Adversarial = new()
    {
        ["digit-space pairs ending in a letter"] = n => string.Concat(Enumerable.Repeat("1 ", n / 2)) + "x",
        ["digit-space pairs, digits on the next line"] = n => string.Concat(Enumerable.Repeat("1 ", n / 2)) + "1\n2 x",
        ["random capitals"] = n => new string([.. Enumerable.Range(0, n).Select(i => (char)('A' + (i * 7919 % 26)))]),
        ["spaces between letters"] = n => "x" + new string(' ', n) + "y",
        ["a label and spaces"] = n => "Gender" + new string(' ', n) + "x",
        ["letters before an at sign"] = n => new string('a', n) + "@",
        ["a disability label, its rate word and spaces (fix round 5, review I-1; B-141)"] = n => "Engellilik oranı" + new string(' ', n) + "x",
        ["a visa label, a year and spaces (fix round 5, review I-1)"] = n => "Vize 2026" + new string(' ', n) + "x",
    };

    public static TheoryData<string> AdversarialLines => [.. Adversarial.Keys];

    // Linear means four times the line takes about four times as long; a rule that backtracks over a run of white space
    // takes about sixteen times (B-141: the disability line measured 13.8 ms at 25,000 spaces and 212.7 ms at 100,000,
    // and on a loaded runner crossed the 1 s match limit, refused as too slow). The ratio of the fastest runs is the
    // bound, so a loaded machine does not fail it, and each line must still be masked, not refused. Both lengths are past
    // the large-object threshold (85,000 bytes), so the garbage collector treats them alike.
    // Measured before the first fix: 100,000 capitals 50.6 s, 100,000 spaces 5.3 s (docs: plan 0015, fix round 2).
    // A line masked in under 250 ms at 200,000 characters is not judged by its ratio (B-144): the spaces line takes about
    // 50 ms there (linear up to 1,600,000 characters: 435 ms), and under the parallel test load it measured 6 ms at
    // 50,000 and 47–52 ms at 200,000, past eight times; a quadratic line is far over the floor: B-141's disability tail
    // put back measured 806.8 ms (×17.0), and the lines before the first fix take seconds.
    private static readonly TimeSpan MaskedLinearFloor = TimeSpan.FromMilliseconds(250);

    [Theory]
    [MemberData(nameof(AdversarialLines))]
    public void AC2_M3_an_adversarial_line_is_masked_in_linear_time(string name)
    {
        string large = Adversarial[name](200_000);
        string small = Adversarial[name](50_000);

        (Mask(small), Mask(large)).ShouldBe((small, large), name);
        (TimeSpan smallTime, TimeSpan largeTime) = Timing.FastestInTurn(() => Mask(small), () => Mask(large));

        double ratio = largeTime / smallTime;
        string measured = $"{name}: 50,000 {smallTime.TotalMilliseconds:F1} ms, 200,000 {largeTime.TotalMilliseconds:F1} ms, ×{ratio:F1}";
        largeTime.ShouldBeLessThan(TimeSpan.FromSeconds(5), measured);
        if (largeTime >= MaskedLinearFloor)
        {
            ratio.ShouldBeLessThan(8, measured);
        }
    }

    [Fact]
    public void AC2_M3_every_pattern_of_the_redactor_has_a_match_timeout()
    {
        Type redactor = typeof(EvidenceRedactor);
        const BindingFlags all = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        Regex[] patterns =
        [
            .. redactor.GetMethods(all).Where(m => m.ReturnType == typeof(Regex) && m.GetParameters().Length == 0).Select(m => (Regex)m.Invoke(null, null)!),
            .. redactor.GetFields(all).Where(f => f.FieldType == typeof(Regex)).Select(f => (Regex)f.GetValue(null)!),
        ];

        patterns.Length.ShouldBeGreaterThan(20);
        foreach (Regex pattern in patterns)
        {
            pattern.MatchTimeout.ShouldNotBe(Regex.InfiniteMatchTimeout, pattern.ToString());
        }
    }

    // B-141: two white-space quantifiers next to each other (\s*, an optional separator, \s* again) let a pattern try
    // every split of a long run of white space, so one match was quadratic, or worse with a third. Every pattern, alone,
    // on a run of 100,000 spaces or tabs: led by nothing, by a rate word (the disability rule) or by a blood group
    // letter, and ended by a letter that fails it. A run four times as long may take at most eight times as long. A
    // pattern done in under 50 ms at 100,000 characters is not judged by its ratio (B-144): a linear pattern takes about
    // 2 ms at 25,000 and 15 ms at 100,000, so a stall of a few milliseconds under load moved it past eight times, while a
    // quadratic one is far over the floor (B-141's disability rate-word runs put back: 164.3 ms, ×16.8) and a worse one
    // crosses the 1 s match limit, caught below (its tail lead put back: past the limit).
    private static readonly TimeSpan LinearFloor = TimeSpan.FromMilliseconds(50);

    [Fact]
    public void AC2_M3_every_pattern_of_the_redactor_is_linear_on_a_run_of_white_space()
    {
        Type redactor = typeof(EvidenceRedactor);
        const BindingFlags all = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        (string Name, Regex Pattern)[] patterns =
        [
            .. redactor.GetMethods(all).Where(m => m.ReturnType == typeof(Regex) && m.GetParameters().Length == 0).Select(m => (m.Name, (Regex)m.Invoke(null, null)!)),
            .. redactor.GetFields(all).Where(f => f.FieldType == typeof(Regex)).Select(f => (f.Name, (Regex)f.GetValue(null)!)),
        ];
        string[] leads = ["", "orani", "a"];
        char[] blanks = [' ', '\t'];
        List<string> slow = [];

        foreach ((string name, Regex pattern) in patterns)
        {
            foreach (string lead in leads)
            {
                foreach (char blank in blanks)
                {
                    string small = lead + new string(blank, 25_000) + "x";
                    string large = lead + new string(blank, 100_000) + "x";
                    (TimeSpan smallTime, TimeSpan largeTime) = (TimeSpan.Zero, TimeSpan.Zero);
                    try
                    {
                        (smallTime, largeTime) = Timing.FastestInTurn(() => pattern.IsMatch(small), () => pattern.IsMatch(large));
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        slow.Add($"{name} [{lead}] + {(blank == ' ' ? "spaces" : "tabs")}: past its 1 s match limit");
                        continue;
                    }

                    if (largeTime >= LinearFloor && largeTime / smallTime >= 8)
                    {
                        slow.Add($"{name} [{lead}] + {(blank == ' ' ? "spaces" : "tabs")}: 25,000 {smallTime.TotalMilliseconds:F1} ms, 100,000 {largeTime.TotalMilliseconds:F1} ms");
                    }
                }
            }
        }

        patterns.Length.ShouldBeGreaterThan(20);
        slow.ShouldBeEmpty();
    }

    [Fact]
    public void AC2_M3_masking_checks_the_time_limit_and_refuses_as_too_slow()
    {
        int checks = 0;
        Action deadline = () =>
        {
            if (++checks > 3)
            {
                throw new FileRefusedException(FileRefusedException.TooSlow);
            }
        };

        Should.Throw<FileRefusedException>(() => EvidenceRedactor.Redact([new CvSection(1, string.Join('\n', Enumerable.Repeat("Synthetic evidence line", 10)))], Ayse, deadline))
            .Code.ShouldBe(FileRefusedException.TooSlow);
    }
}

/// <summary>
/// B-144: the redactor's timing cases run after the parallel tests of the assembly, one at a time, so no other test of the
/// assembly competes with them for the processor while they measure.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RedactorTimingCollection
{
    public const string Name = "Redactor timing";
}
