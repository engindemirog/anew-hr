using AnewHr.Application.Features.Candidates.Import;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>
/// Spec 0022, AC-1, AC-2 and AC-3: the row rules. Spec 0010's field rules with their boundaries, the character and
/// formula rules, the import's date forms and code values in any letter case, spec 0021's apostrophe round trip, and
/// duplicates inside the file — every refusal as (row, column, reason), in row and column order, never a value.
/// </summary>
public sealed class CandidateImportRowsTests
{
    /// <summary>5 December 2026 (UTC): today for every case.</summary>
    private static readonly DateOnly Today = new(2026, 12, 5);

    private static int number = 1;

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static CsvRow Row(
        string fullName = "Ayşe Yılmaz",
        string email = "ayse@example.test",
        string phone = "",
        string source = "Email",
        string consent = "Given",
        string? consentDate = null,
        string? retention = null,
        int? at = null) =>
        new(at ?? ++number, 7, [fullName, email, phone, source, consent, consentDate ?? Iso(Today.AddDays(-3)), retention ?? Iso(Today.AddYears(1))]);

    private static ImportRowsResult Check(params CsvRow[] rows) => CandidateImportRows.Check(rows, Today);

    private static ImportRefusal Only(CsvRow row)
    {
        ImportRowsResult result = Check(row);
        result.Candidates.ShouldBeEmpty();
        return result.Refusals.ShouldHaveSingleItem();
    }

    private static void Refused(CsvRow row, ImportColumn? column, ImportReason reason)
    {
        ImportRefusal refusal = Only(row);
        refusal.Row.ShouldBe(row.Number);
        refusal.Column.ShouldBe(column);
        refusal.Reason.ShouldBe(reason);
    }

    private static ImportCandidateRow Accepted(CsvRow row)
    {
        ImportRowsResult result = Check(row);
        result.Refusals.ShouldBeEmpty();
        return result.Candidates.ShouldHaveSingleItem();
    }

    [Fact]
    public void AC1_a_valid_row_is_trimmed_and_typed()
    {
        ImportCandidateRow row = Accepted(Row(fullName: "  Ayşe Yılmaz ", email: " Ayse@Example.test ", phone: " +90 555 111 22 33 ", source: "jobboard", consent: "given", consentDate: "01.12.2026", retention: "2027-06-30"));

        row.FullName.ShouldBe("Ayşe Yılmaz");
        row.Email.ShouldBe("Ayse@Example.test", "stored as written, trimmed");
        row.Phone.ShouldBe("+90 555 111 22 33");
        row.Source.ShouldBe(CandidateSource.JobBoard);
        row.ConsentStatus.ShouldBe(ConsentStatus.Given);
        row.ConsentDate.ShouldBe(new DateOnly(2026, 12, 1));
        row.RetentionEndsOn.ShouldBe(new DateOnly(2027, 6, 30));
    }

    [Theory]
    [InlineData("NotGiven")]
    [InlineData("notgiven")]
    [InlineData("NOTGIVEN")]
    public void AC1_not_given_without_a_date_in_any_letter_case(string consent)
    {
        ImportCandidateRow row = Accepted(Row(consent: consent, consentDate: string.Empty, email: string.Empty, phone: "0555 111 22 33"));

        row.ConsentStatus.ShouldBe(ConsentStatus.NotGiven);
        row.ConsentDate.ShouldBeNull();
        row.Email.ShouldBeNull();
    }

    [Theory]
    [InlineData("email", CandidateSource.Email)]
    [InlineData("REFERRAL", CandidateSource.Referral)]
    [InlineData("JobBoard", CandidateSource.JobBoard)]
    [InlineData("other", CandidateSource.Other)]
    public void AC1_source_codes_in_any_letter_case(string source, CandidateSource expected) => Accepted(Row(source: source)).Source.ShouldBe(expected);

    [Fact]
    public void AC1_the_apostrophe_spec_0021_writes_is_removed_and_any_other_is_kept()
    {
        Accepted(Row(phone: "'+90 555 111 22 33")).Phone.ShouldBe("+90 555 111 22 33");
        Accepted(Row(fullName: "'Arcy Yılmaz")).FullName.ShouldBe("'Arcy Yılmaz");
        Accepted(Row(fullName: "O'Brien")).FullName.ShouldBe("O'Brien");
    }

    [Fact]
    public void AC2_boundaries_are_accepted()
    {
        Accepted(Row(fullName: new string('a', 150)));
        Accepted(Row(email: new string('a', 241) + "@example.test")).Email!.Length.ShouldBe(254);
        Accepted(Row(phone: "5551112", email: string.Empty));
        Accepted(Row(phone: "+90 (555) 111-22-33", email: string.Empty)).Phone!.Length.ShouldBe(19);
        Accepted(Row(phone: "+90 (555) 111 - 2233", email: string.Empty)).Phone!.Length.ShouldBe(20);
        Accepted(Row(consentDate: Iso(Today)));
        Accepted(Row(consentDate: Iso(Today.AddYears(-2))));
        Accepted(Row(retention: Iso(Today.AddDays(1))));
        Accepted(Row(retention: Iso(Today.AddYears(2))));
    }

    public static TheoryData<string, ImportColumn, ImportReason> FieldRefusals => new()
    {
        { "empty name", ImportColumn.FullName, ImportReason.Required },
        { "151-character name", ImportColumn.FullName, ImportReason.TooLong },
        { "no e-mail and no phone", ImportColumn.Email, ImportReason.ContactRequired },
        { "e-mail without @", ImportColumn.Email, ImportReason.Email },
        { "e-mail of 255 characters", ImportColumn.Email, ImportReason.TooLong },
        { "phone of 6 characters", ImportColumn.Phone, ImportReason.Phone },
        { "phone of 21 characters", ImportColumn.Phone, ImportReason.Phone },
        { "phone with a letter", ImportColumn.Phone, ImportReason.Phone },
        { "phone with 6 digits", ImportColumn.Phone, ImportReason.Phone },
        { "unknown source", ImportColumn.Source, ImportReason.Source },
        { "missing source", ImportColumn.Source, ImportReason.Required },
        { "missing consent status", ImportColumn.ConsentStatus, ImportReason.Required },
        { "Withdrawn", ImportColumn.ConsentStatus, ImportReason.ConsentStatus },
        { "Given without a date", ImportColumn.ConsentDate, ImportReason.Required },
        { "NotGiven with a date", ImportColumn.ConsentDate, ImportReason.DateNotAllowed },
        { "consent date tomorrow", ImportColumn.ConsentDate, ImportReason.DateFuture },
        { "consent date two years and a day back", ImportColumn.ConsentDate, ImportReason.DateTooOld },
        { "retention end today", ImportColumn.RetentionEnd, ImportReason.RetentionTooSoon },
        { "retention end missing", ImportColumn.RetentionEnd, ImportReason.Required },
        { "retention end two years and a day ahead", ImportColumn.RetentionEnd, ImportReason.RetentionTooLate },
        { "date 01/15/2027", ImportColumn.RetentionEnd, ImportReason.Date },
        { "date 2027-1-5", ImportColumn.RetentionEnd, ImportReason.Date },
        { "date with a time", ImportColumn.RetentionEnd, ImportReason.Date },
        { "date as a serial number", ImportColumn.RetentionEnd, ImportReason.Date },
        { "date 31.02.2027", ImportColumn.RetentionEnd, ImportReason.Date },
        { "date 2027.01.15", ImportColumn.RetentionEnd, ImportReason.Date },
    };

    private static CsvRow FieldCase(string name) => name switch
    {
        "empty name" => Row(fullName: "   "),
        "151-character name" => Row(fullName: new string('a', 151)),
        "no e-mail and no phone" => Row(email: " ", phone: ""),
        "e-mail without @" => Row(email: "ayse.example.test"),
        "e-mail of 255 characters" => Row(email: new string('a', 242) + "@example.test"),
        "phone of 6 characters" => Row(phone: "555111"),
        "phone of 21 characters" => Row(phone: "+90 (555) 111 - 22 33"),
        "phone with a letter" => Row(phone: "555 111 22 3x"),
        "phone with 6 digits" => Row(phone: "+(55) 51-11"),
        "unknown source" => Row(source: "LinkedIn"),
        "missing source" => Row(source: ""),
        "missing consent status" => Row(consent: ""),
        "Withdrawn" => Row(consent: "Withdrawn"),
        "Given without a date" => Row(consentDate: ""),
        "NotGiven with a date" => Row(consent: "NotGiven"),
        "consent date tomorrow" => Row(consentDate: Iso(Today.AddDays(1))),
        "consent date two years and a day back" => Row(consentDate: Iso(Today.AddYears(-2).AddDays(-1))),
        "retention end today" => Row(retention: Iso(Today)),
        "retention end missing" => Row(retention: ""),
        "retention end two years and a day ahead" => Row(retention: Iso(Today.AddYears(2).AddDays(1))),
        "date 01/15/2027" => Row(retention: "01/15/2027"),
        "date 2027-1-5" => Row(retention: "2027-1-5"),
        "date with a time" => Row(retention: "2027-01-15 10:00"),
        "date as a serial number" => Row(retention: "46402"),
        "date 31.02.2027" => Row(retention: "31.02.2027"),
        "date 2027.01.15" => Row(retention: "2027.01.15"),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [MemberData(nameof(FieldRefusals))]
    public void AC2_each_field_refusal_of_spec_0010_names_its_row_column_and_reason(string name, ImportColumn column, ImportReason reason) =>
        Refused(FieldCase(name), column, reason);

    [Theory]
    [InlineData("Ayşe\u0007Yılmaz")]
    [InlineData("Ayşe\nYılmaz")]
    [InlineData("Ayşe\r\nYılmaz")]
    [InlineData("Ayşe Yılmaz\n")]
    [InlineData("\tAyşe Yılmaz")]
    [InlineData("Ayşe\u0085Yılmaz")]
    [InlineData("\u202EzamlıY eşyA")]
    [InlineData("\u202AAyşe Yılmaz")]
    [InlineData("Ayşe\u2066Yılmaz")]
    [InlineData("Ayşe Yılmaz\u2069")]
    [InlineData("Ayşe\uFEFFYılmaz")]
    [InlineData("Ayşe\u0000Yılmaz")]
    public void AC2_a_control_bidi_or_byte_order_mark_character_is_refused_even_at_the_edge(string fullName) =>
        Refused(Row(fullName: fullName), ImportColumn.FullName, ImportReason.Character);

    [Theory]
    [InlineData("Ayşe\u202FYılmaz")]
    [InlineData("Ayşe\u206AYılmaz")]
    public void AC2_the_characters_just_outside_the_two_bidi_ranges_are_not_refused(string fullName) =>
        Accepted(Row(fullName: fullName)).FullName.ShouldBe(fullName);

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+Ayşe")]
    [InlineData("-Ayşe")]
    [InlineData("@Ayşe")]
    [InlineData("＝Ayşe")]
    [InlineData("＋Ayşe")]
    [InlineData("－Ayşe")]
    [InlineData("＠Ayşe")]
    [InlineData("'=1+1")]
    [InlineData("'＠Ayşe")]
    [InlineData("  =1+1")]
    public void AC2_a_name_starting_with_a_formula_character_is_refused_also_after_a_removed_apostrophe(string fullName) =>
        Refused(Row(fullName: fullName), ImportColumn.FullName, ImportReason.Formula);

    [Theory]
    [InlineData("=a@example.test")]
    [InlineData("+a@example.test")]
    [InlineData("-a@example.test")]
    [InlineData("@a@example.test")]
    [InlineData("＝a@example.test")]
    [InlineData("＋a@example.test")]
    [InlineData("－a@example.test")]
    [InlineData("＠a@example.test")]
    [InlineData("'-a@example.test")]
    public void AC2_an_email_starting_with_a_formula_character_is_refused(string email) =>
        Refused(Row(email: email), ImportColumn.Email, ImportReason.Formula);

    [Fact]
    public void AC2_a_row_with_a_field_more_or_less_is_refused_once_as_a_row()
    {
        Refused(new CsvRow(4, 8, ["a", "a@example.test", "", "Email", "Given", Iso(Today), Iso(Today.AddYears(1))]), null, ImportReason.FieldCount);
        Refused(new CsvRow(5, 6, ["a", "a@example.test", "", "Email", "Given", Iso(Today), null]), null, ImportReason.FieldCount);
    }

    [Fact]
    public void AC4_every_refusal_is_listed_in_row_order_then_column_order()
    {
        ImportRowsResult result = Check(
            Row(at: 2, email: "r2@example.test"),
            Row(at: 3, email: "r3@example.test", fullName: "", phone: "1", source: "x", retention: "x"),
            Row(at: 5, consent: "x", email: "bad"),
            new CsvRow(6, 3, ["a", "b", "c", null, null, null, null]));

        result.Refusals.Select(r => (r.Row, r.Column, r.Reason)).ShouldBe(
        [
            (3, ImportColumn.FullName, ImportReason.Required),
            (3, ImportColumn.Phone, ImportReason.Phone),
            (3, ImportColumn.Source, ImportReason.Source),
            (3, ImportColumn.RetentionEnd, ImportReason.Date),
            (5, ImportColumn.Email, ImportReason.Email),
            (5, ImportColumn.ConsentStatus, ImportReason.ConsentStatus),
            (6, null, ImportReason.FieldCount),
        ]);
        result.Candidates.ShouldBeEmpty("one refused row refuses them all");
    }

    [Fact]
    public void AC3_two_rows_with_the_same_email_in_other_letter_case_and_spaces_are_both_refused()
    {
        ImportRowsResult result = Check(Row(at: 2, email: "Ayse@Example.test"), Row(at: 3, email: "x@example.test"), Row(at: 4, email: "  ayse@example.TEST "));

        result.Refusals.Select(r => (r.Row, r.Column, r.Reason)).ShouldBe([(2, ImportColumn.Email, ImportReason.DuplicateInFile), (4, ImportColumn.Email, ImportReason.DuplicateInFile)]);
    }

    [Fact]
    public void AC3_two_rows_with_the_same_phone_digits_are_both_refused()
    {
        ImportRowsResult result = Check(Row(at: 2, email: "a@example.test", phone: "+90 (555) 111 22 33"), Row(at: 3, email: "b@example.test", phone: "905551112233"));

        result.Refusals.Select(r => (r.Row, r.Column, r.Reason)).ShouldBe([(2, ImportColumn.Phone, ImportReason.DuplicateInFile), (3, ImportColumn.Phone, ImportReason.DuplicateInFile)]);
    }

    [Fact]
    public void AC3_two_rows_with_the_same_dotted_capital_i_address_are_both_refused()
    {
        ImportRowsResult result = Check(Row(at: 2, email: "İLKYAZ.QA22@import.example.test"), Row(at: 3, email: " İlkyaz.qa22@IMPORT.example.test "));

        result.Refusals.Select(r => (r.Row, r.Column, r.Reason)).ShouldBe([(2, ImportColumn.Email, ImportReason.DuplicateInFile), (3, ImportColumn.Email, ImportReason.DuplicateInFile)]);
    }

    [Theory]
    [InlineData("ILKER@example.test", "ilker@example.test", true)]
    [InlineData("İLKER@example.test", "İlker@example.test", true)]
    [InlineData("İLKER@example.test", "ilker@example.test", false)]
    [InlineData("ılker@example.test", "ilker@example.test", false)]
    [InlineData("ılker@example.test", "Ilker@example.test", false)]
    [InlineData("ılker@example.test", "ıLKER@example.test", true)]
    [InlineData("ÇAĞRI@example.test", "ÇaĞri@EXAMPLE.test", true)]
    [InlineData("ÇAĞRI@example.test", "çağri@example.test", false)]
    public void AC3_in_the_file_only_the_ASCII_letters_fold_dotted_and_dotless_i_match_only_themselves(string first, string second, bool duplicate)
    {
        ImportRowsResult result = Check(Row(at: 2, email: first), Row(at: 3, email: second));

        result.Refusals.Count.ShouldBe(duplicate ? 2 : 0);
    }

    [Fact]
    public void AC3_the_email_key_folds_A_to_Z_and_nothing_else()
    {
        EmailKey.Of("İLKYAZ.QA22@IMPORT.Example.TEST").ShouldBe("İlkyaz.qa22@import.example.test");
        EmailKey.Of("ıIÇçĞŞÖÜÉ@X.TEST").ShouldBe("ıiÇçĞŞÖÜÉ@x.test");
        EmailKey.Of("plain@example.test").ShouldBe("plain@example.test");
    }

    [Fact]
    public void AC3_a_value_that_fails_its_own_rule_is_not_checked_for_duplicates()
    {
        ImportRowsResult result = Check(Row(at: 2, email: "bad"), Row(at: 3, email: "bad"));

        result.Refusals.Select(r => r.Reason).ShouldBe([ImportReason.Email, ImportReason.Email]);
        result.EmailKeys.ShouldBeEmpty();
    }

    [Fact]
    public void AC3_rows_matching_candidates_on_file_are_refused_on_that_column()
    {
        ImportRowsResult result = Check(
            Row(at: 2, email: "On@File.example.test"),
            Row(at: 3, email: "new@example.test", phone: "0 (555) 999 88 77"),
            Row(at: 4, email: "fresh@example.test"));
        result.EmailKeys.ShouldBe(["on@file.example.test", "new@example.test", "fresh@example.test"]);
        result.PhoneDigits.ShouldBe(["05559998877"]);

        result.AddOnFile(new HashSet<string> { "on@file.example.test" }, new HashSet<string> { "05559998877" });

        result.Refusals.Select(r => (r.Row, r.Column, r.Reason)).ShouldBe([(2, ImportColumn.Email, ImportReason.OnFile), (3, ImportColumn.Phone, ImportReason.OnFile)]);
        result.Candidates.ShouldBeEmpty();
    }

    [Fact]
    public void A_refusal_holds_no_string_so_no_value_can_reach_an_answer()
    {
        typeof(ImportRefusal).GetProperties().ShouldNotContain(p => p.PropertyType == typeof(string));
        Accepted(Row(fullName: "Distinctive Name")).ToString().ShouldNotContain("Distinctive");
    }
}
