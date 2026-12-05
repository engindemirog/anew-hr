using AnewHr.Application.Features.Candidates.Commands.RecordCandidate;
using AnewHr.Application.Features.Candidates.Commands.RecordConsent;
using FluentValidation.Results;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>
/// Spec 0010, AC-3 and AC-5 (dates): every boundary of Requirement 2 on a fixed clock (FakeTimeProvider), the
/// reason at its field, never the refused value (S3).
/// </summary>
public sealed class CandidateContentValidatorTests
{
    private readonly CandidateTestBed _bed = new();

    private DateOnly Today => _bed.Today;

    private static string Iso(DateOnly date) => CandidateTestBed.Iso(date);

    private ValidationResult Validate(RecordCandidateCommand command) => new RecordCandidateCommandValidator(_bed.Time).Validate(command);

    private static string[] Codes(ValidationResult result, string property) =>
        [.. result.Errors.Where(e => e.PropertyName == property).Select(e => e.ErrorMessage)];

    private void Refused(RecordCandidateCommand command, string property, string code)
    {
        ValidationResult result = Validate(command);
        result.IsValid.ShouldBeFalse();
        Codes(result, property).ShouldContain(code, $"{property}: {string.Join(", ", result.Errors.Select(e => $"{e.PropertyName}={e.ErrorMessage}"))}");
    }

    private void Accepted(RecordCandidateCommand command)
    {
        ValidationResult result = Validate(command);
        result.Errors.Select(e => $"{e.PropertyName}={e.ErrorMessage}").ShouldBeEmpty();
    }

    [Fact]
    public void AC3_a_complete_candidate_is_accepted() => Accepted(_bed.Command(phone: "+90 (555) 123-45-67"));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AC3_an_empty_name_is_refused(string name) => Refused(_bed.Command(fullName: name), "FullName", "validation.required");

    [Fact]
    public void AC3_a_name_of_150_characters_is_accepted_and_151_refused_after_trimming()
    {
        Accepted(_bed.Command(fullName: "  " + new string('a', 150) + "  "));
        Refused(_bed.Command(fullName: new string('a', 151)), "FullName", "validation.too-long");
    }

    [Fact]
    public void AC3_neither_e_mail_nor_phone_is_refused_at_both_fields()
    {
        RecordCandidateCommand command = _bed.Command(email: " ", phone: null);
        Refused(command, "Email", "candidates.contact-required");
        Refused(command, "Phone", "candidates.contact-required");
    }

    [Fact]
    public void AC3_a_phone_alone_or_an_e_mail_alone_is_enough()
    {
        Accepted(_bed.Command(email: null, phone: "5551234567"));
        Accepted(_bed.Command(email: "a@b", phone: ""));
    }

    [Theory]
    [InlineData("ayse.example.test")]
    [InlineData("@example.test")]
    [InlineData("ayse@")]
    [InlineData("ay se@example.test")]
    [InlineData("a@b@c")]
    public void AC3_an_e_mail_that_is_not_an_address_is_refused(string email) => Refused(_bed.Command(email: email), "Email", "validation.email");

    [Fact]
    public void AC3_an_e_mail_of_254_characters_is_accepted_and_255_refused()
    {
        string local = new('a', 64);
        string Of(int length) => local + "@" + new string('d', length - local.Length - 1);
        Of(254).Length.ShouldBe(254);
        Accepted(_bed.Command(email: Of(254)));
        Refused(_bed.Command(email: Of(255)), "Email", "validation.too-long");
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("+90 (555) 123-4567 1")]
    [InlineData("  1234567  ")]
    public void AC3_a_7_and_a_20_character_phone_are_accepted(string phone) => Accepted(_bed.Command(phone: phone));

    [Theory]
    [InlineData("123456")] // 6 characters
    [InlineData("+90 (555) 123-4567 12")] // 21 characters
    [InlineData("555 123 45 6x")] // a letter
    [InlineData("+(12) 3-456")] // 6 digits
    [InlineData("555.123.4567")] // another character
    public void AC3_a_phone_outside_the_rule_is_refused(string phone) => Refused(_bed.Command(phone: phone), "Phone", "candidates.phone-invalid");

    [Theory]
    [InlineData("", "validation.required")]
    [InlineData("Linkedin", "candidates.source-invalid")]
    [InlineData("email", "candidates.source-invalid")]
    [InlineData("0", "candidates.source-invalid")]
    public void AC3_a_missing_or_unknown_source_is_refused(string source, string code) => Refused(_bed.Command(source: source), "Source", code);

    [Theory]
    [InlineData("Email")]
    [InlineData("Referral")]
    [InlineData("JobBoard")]
    [InlineData("Other")]
    public void AC3_every_source_is_accepted(string source) => Accepted(_bed.Command(source: source));

    [Theory]
    [InlineData("", "validation.required")]
    [InlineData("Withdrawn", "candidates.consent-invalid")]
    [InlineData("given", "candidates.consent-invalid")]
    public void AC3_a_missing_consent_status_or_withdrawn_at_intake_is_refused(string consent, string code) =>
        Refused(_bed.Command(consent: consent, consentDate: null), "ConsentStatus", code);

    [Fact]
    public void AC3_given_needs_a_date_and_not_given_has_none()
    {
        Refused(_bed.Command(consent: "Given", consentDate: null), "ConsentDate", "validation.required");
        Refused(_bed.Command(consent: "Given", consentDate: "05.12.2026"), "ConsentDate", "validation.date");
        Refused(_bed.Command(consent: "NotGiven", consentDate: Iso(Today)), "ConsentDate", "candidates.date-not-allowed");
        Accepted(_bed.Command(consent: "NotGiven", consentDate: null));
    }

    [Fact]
    public void AC3_a_consent_date_today_and_exactly_two_years_back_are_accepted_tomorrow_and_a_day_more_are_refused()
    {
        Accepted(_bed.Command(consentDate: Iso(Today)));
        Accepted(_bed.Command(consentDate: Iso(Today.AddYears(-2))));
        Refused(_bed.Command(consentDate: Iso(Today.AddDays(1))), "ConsentDate", "candidates.date-future");
        Refused(_bed.Command(consentDate: Iso(Today.AddYears(-2).AddDays(-1))), "ConsentDate", "candidates.date-too-old");
    }

    [Fact]
    public void AC3_a_retention_end_tomorrow_and_exactly_two_years_ahead_are_accepted_today_missing_and_a_day_more_are_refused()
    {
        Accepted(_bed.Command(retentionEndsOn: Iso(Today.AddDays(1))));
        Accepted(_bed.Command(retentionEndsOn: Iso(Today.AddYears(2))));
        Refused(_bed.Command(retentionEndsOn: Iso(Today)), "RetentionEndsOn", "candidates.retention-too-soon");
        Refused(_bed.Command(retentionEndsOn: Iso(Today.AddDays(-3))), "RetentionEndsOn", "candidates.retention-too-soon");
        Refused(_bed.Command(retentionEndsOn: ""), "RetentionEndsOn", "validation.required");
        Refused(_bed.Command(retentionEndsOn: "2027-13-01"), "RetentionEndsOn", "validation.date");
        Refused(_bed.Command(retentionEndsOn: Iso(Today.AddYears(2).AddDays(1))), "RetentionEndsOn", "candidates.retention-too-late");
    }

    [Fact]
    public void AC3_today_is_the_UTC_date_just_before_and_after_midnight()
    {
        // 23:59:59 UTC on 5 December: still the 5th, whatever the machine's zone.
        _bed.Time.SetUtcNow(new DateTimeOffset(2026, 12, 5, 23, 59, 59, TimeSpan.Zero));
        Accepted(_bed.Command(consentDate: "2026-12-05", retentionEndsOn: "2026-12-06"));
        Refused(_bed.Command(consentDate: "2026-12-06"), "ConsentDate", "candidates.date-future");

        _bed.Time.Advance(TimeSpan.FromSeconds(1)); // 6 December 00:00:00 UTC
        Accepted(_bed.Command(consentDate: "2026-12-06", retentionEndsOn: "2026-12-07"));
        Refused(_bed.Command(retentionEndsOn: "2026-12-06"), "RetentionEndsOn", "candidates.retention-too-soon");
    }

    [Fact]
    public void AC3_on_29_February_the_two_year_bounds_are_28_February()
    {
        var bed = new FakeTimeProvider(new DateTimeOffset(2028, 2, 29, 12, 0, 0, TimeSpan.Zero));
        var validator = new RecordCandidateCommandValidator(bed);
        RecordCandidateCommand With(string consentDate, string retention) =>
            new("Ayşe", "a@b.c", null, "Email", "Given", consentDate, retention);

        validator.Validate(With("2026-02-28", "2030-02-28")).IsValid.ShouldBeTrue();
        validator.Validate(With("2026-02-27", "2030-02-28")).Errors.Select(e => e.ErrorMessage).ShouldBe(["candidates.date-too-old"]);
        validator.Validate(With("2026-02-28", "2030-03-01")).Errors.Select(e => e.ErrorMessage).ShouldBe(["candidates.retention-too-late"]);
    }

    [Fact]
    public void AC3_no_error_carries_the_refused_value()
    {
        const string Email = "secret-person.example.test";
        const string Phone = "555-SECRET-1";
        ValidationResult result = Validate(_bed.Command(email: Email, phone: Phone, fullName: new string('n', 151)));

        result.Errors.Count.ShouldBeGreaterThanOrEqualTo(3);
        foreach (ValidationFailure error in result.Errors)
        {
            error.ErrorMessage.ShouldNotContain("secret", Case.Insensitive);
            error.ErrorMessage.ShouldNotContain("nnnn");
        }
    }

    [Theory]
    [InlineData("", "Status", "validation.required")]
    [InlineData("Revoked", "Status", "candidates.consent-invalid")]
    public void AC5_a_consent_change_needs_a_known_status(string status, string property, string code)
    {
        ValidationResult result = new RecordConsentCommandValidator(_bed.Time).Validate(new RecordConsentCommand(Guid.NewGuid(), status, Iso(Today), 1));
        Codes(result, property).ShouldBe([code]);
    }

    [Fact]
    public void AC5_a_consent_change_date_is_not_in_the_future_nor_more_than_two_years_back()
    {
        var validator = new RecordConsentCommandValidator(_bed.Time);
        RecordConsentCommand With(string? date) => new(Guid.NewGuid(), "Given", date, 1);

        validator.Validate(With(Iso(Today))).IsValid.ShouldBeTrue();
        validator.Validate(With(Iso(Today.AddYears(-2)))).IsValid.ShouldBeTrue();
        Codes(validator.Validate(With(Iso(Today.AddDays(1)))), "Date").ShouldBe(["candidates.date-future"]);
        Codes(validator.Validate(With(Iso(Today.AddYears(-2).AddDays(-1)))), "Date").ShouldBe(["candidates.date-too-old"]);
        Codes(validator.Validate(With(null)), "Date").ShouldBe(["validation.required"]);
    }
}
