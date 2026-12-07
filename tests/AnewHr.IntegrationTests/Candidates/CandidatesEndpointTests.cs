using System.Globalization;
using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Support;
using Shouldly;

namespace AnewHr.IntegrationTests.Candidates;

/// <summary>
/// Spec 0010, AC-1, AC-3, AC-4, AC-5, AC-6, AC-9 through the API on PostgreSQL: recording, field errors without
/// the refused values, the list and the record, consent changes, adding to positions, the records and the logs.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidatesEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static async Task<(PositionInstall Install, CandidateApi Candidates)> InstallAsync(string connectionString, CapturingLoggerProvider? logs = null)
    {
        PositionInstall install = await PositionInstall.CreateAsync(connectionString, logs);
        return (install, new CandidateApi(install.Auth, install));
    }

    [Theory]
    [InlineData("sena@acme.test")]
    [InlineData("mert@acme.test")]
    public async Task AC1_an_HR_specialist_and_an_HR_manager_record_a_candidate_and_the_record_shows_every_value_trimmed(string email)
    {
        (PositionInstall install, CandidateApi candidates) = await InstallAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string token = await install.TokenAsync(email);

        ApiResult first = await candidates.RecordAsync(token, fullName: "  Ayşe Yılmaz ", email: " ayse@example.test ", phone: " +90 555 123 45 67 ", source: "Referral");
        ApiResult second = await candidates.RecordAsync(token, fullName: "Bora Kaya", email: null, phone: "5551234567", consentStatus: "NotGiven", consentDate: null);

        first.Status.ShouldBe(HttpStatusCode.Created, first.Body);
        first.Json.GetProperty("businessId").GetString().ShouldBe("A-0001");
        second.Json.GetProperty("businessId").GetString().ShouldBe("A-0002");
        JsonElement record = (await candidates.GetAsync(token, first.Json.GetProperty("id").GetGuid())).Json;
        record.GetProperty("businessId").GetString().ShouldBe("A-0001");
        record.GetProperty("fullName").GetString().ShouldBe("Ayşe Yılmaz");
        record.GetProperty("email").GetString().ShouldBe("ayse@example.test");
        record.GetProperty("phone").GetString().ShouldBe("+90 555 123 45 67");
        record.GetProperty("source").GetString().ShouldBe("Referral");
        record.GetProperty("consentStatus").GetString().ShouldBe("Given");
        record.GetProperty("consentDate").GetString().ShouldBe(CandidateApi.Iso(candidates.Today));
        record.GetProperty("retentionEndsOn").GetString().ShouldBe(CandidateApi.Iso(candidates.Today.AddYears(1)));
        record.GetProperty("retentionEnded").GetBoolean().ShouldBeFalse();
        record.GetProperty("applications").GetArrayLength().ShouldBe(0);
        JsonElement other = (await candidates.GetAsync(token, second.Json.GetProperty("id").GetGuid())).Json;
        other.GetProperty("email").ValueKind.ShouldBe(JsonValueKind.Null);
        other.GetProperty("consentDate").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task AC3_a_refused_recording_names_its_fields_never_echoes_the_values_and_changes_nothing()
    {
        (PositionInstall install, CandidateApi candidates) = await InstallAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string sena = await install.TokenAsync("sena@acme.test");

        ApiResult refused = await candidates.RecordAsync(
            sena, fullName: new string('Z', 151), email: "zeynep-secret.example.test", phone: "555-SECRET", source: "LinkedIn", consentStatus: "Withdrawn", retentionEndsOn: CandidateApi.Iso(candidates.Today));

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.BadRequest, "validation"));
        JsonElement errors = refused.Json.GetProperty("errors");
        errors.GetProperty("fullName")[0].GetString().ShouldBe("validation.too-long");
        errors.GetProperty("email")[0].GetString().ShouldBe("validation.email");
        errors.GetProperty("phone")[0].GetString().ShouldBe("candidates.phone-invalid");
        errors.GetProperty("source")[0].GetString().ShouldBe("candidates.source-invalid");
        errors.GetProperty("consentStatus")[0].GetString().ShouldBe("candidates.consent-invalid");
        errors.GetProperty("retentionEndsOn")[0].GetString().ShouldBe("candidates.retention-too-soon");
        refused.Body.ShouldNotContain("SECRET", Case.Insensitive);
        refused.Body.ShouldNotContain("ZZZZ");
        (await candidates.CandidateCountAsync()).ShouldBe(0);
        (await candidates.CandidateRecordsAsync()).ShouldBeEmpty();
        (await candidates.RecordAsync(sena)).Json.GetProperty("businessId").GetString().ShouldBe("A-0001"); // a refused recording took no number
    }

    [Fact]
    public async Task AC3_the_boundaries_are_accepted_through_the_API()
    {
        (PositionInstall install, CandidateApi candidates) = await InstallAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string sena = await install.TokenAsync("sena@acme.test");
        string longEmail = new string('a', 64) + "@" + new string('d', 189);

        ApiResult accepted = await candidates.RecordAsync(
            sena, fullName: new string('N', 150), email: longEmail, phone: "+90 (555) 123-4567 1", consentDate: CandidateApi.Iso(candidates.Today.AddYears(-2)), retentionEndsOn: CandidateApi.Iso(candidates.Today.AddYears(2)));
        ApiResult alsoAccepted = await candidates.RecordAsync(sena, phone: "1234567", email: null, retentionEndsOn: CandidateApi.Iso(candidates.Today.AddDays(1)));

        accepted.Status.ShouldBe(HttpStatusCode.Created, accepted.Body);
        alsoAccepted.Status.ShouldBe(HttpStatusCode.Created, alsoAccepted.Body);
    }

    [Fact]
    public async Task AC4_HR_lists_every_candidate_newest_first_with_id_name_source_consent_and_retention()
    {
        (PositionInstall install, CandidateApi candidates) = await InstallAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string sena = await install.TokenAsync("sena@acme.test");
        (await candidates.ListAsync(sena)).Json.GetProperty("candidates").GetArrayLength().ShouldBe(0);
        await candidates.RecordedAsync(sena, fullName: "First");
        await candidates.RecordedAsync(sena, fullName: "Second", consentStatus: "NotGiven");

        JsonElement list = (await candidates.ListAsync(sena)).Json.GetProperty("candidates");

        list.EnumerateArray().Select(c => c.GetProperty("businessId").GetString()).ShouldBe(["A-0002", "A-0001"]);
        JsonElement newest = list[0];
        newest.EnumerateObject().Select(p => p.Name).ShouldBe(["id", "businessId", "fullName", "source", "consentStatus", "retentionEndsOn", "retentionEnded"]);
        (newest.GetProperty("fullName").GetString(), newest.GetProperty("consentStatus").GetString()).ShouldBe(("Second", "NotGiven"));
    }

    [Fact]
    public async Task AC5_HR_records_the_three_consent_changes_and_the_wrong_ones_are_refused()
    {
        (PositionInstall install, CandidateApi candidates) = await InstallAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await candidates.RecordedAsync(sena, consentStatus: "NotGiven");
        string today = CandidateApi.Iso(candidates.Today);
        async Task<ApiResult> Change(string status, string? date)
        {
            install.Clock.Advance(TimeSpan.FromSeconds(1)); // the records follow one another in time
            return await candidates.ConsentAsync(sena, id, status, date, await candidates.VersionAsync(sena, id));
        }

        (await Change("Withdrawn", today)).Code.ShouldBe("candidates.consent-transition");
        (await Change("NotGiven", today)).Code.ShouldBe("candidates.consent-transition");
        ApiResult given = await Change("Given", today);
        given.Status.ShouldBe(HttpStatusCode.OK, given.Body);
        given.Json.GetProperty("consentStatus").GetString().ShouldBe("Given");
        (await Change("Given", today)).Code.ShouldBe("candidates.consent-transition");
        (await Change("Withdrawn", CandidateApi.Iso(candidates.Today.AddDays(1)))).Json.GetProperty("errors").GetProperty("date")[0].GetString().ShouldBe("candidates.date-future");
        (await Change("Withdrawn", CandidateApi.Iso(candidates.Today.AddYears(-2).AddDays(-1)))).Json.GetProperty("errors").GetProperty("date")[0].GetString().ShouldBe("candidates.date-too-old");
        (await Change("Withdrawn", CandidateApi.Iso(candidates.Today.AddDays(-1)))).Code.ShouldBe("candidates.consent-date-order");
        (await Change("Withdrawn", today)).Json.GetProperty("consentStatus").GetString().ShouldBe("Withdrawn");
        JsonElement again = (await Change("Given", today)).Json;
        (again.GetProperty("consentStatus").GetString(), again.GetProperty("consentDate").GetString()).ShouldBe(("Given", today));

        List<CandidateChangeRecord> records = await candidates.CandidateRecordsAsync();
        records.Select(r => (r.Kind, r.OldConsentStatus, r.NewConsentStatus)).ShouldBe(
        [
            (CandidateChangeKind.Created, null, ConsentStatus.NotGiven),
            (CandidateChangeKind.ConsentRecorded, ConsentStatus.NotGiven, ConsentStatus.Given),
            (CandidateChangeKind.ConsentRecorded, ConsentStatus.Given, ConsentStatus.Withdrawn),
            (CandidateChangeKind.ConsentRecorded, ConsentStatus.Withdrawn, ConsentStatus.Given),
        ]);
        records.ShouldAllBe(r => r.ActorUserId == install.Specialist.Id && r.CandidateId == id);
    }

    [Fact]
    public async Task AC6_HR_adds_a_candidate_to_an_open_position_and_it_shows_on_the_record_and_the_positions_card()
    {
        (PositionInstall install, CandidateApi candidates) = await InstallAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string sena = await install.TokenAsync("sena@acme.test");
        Guid candidate = await candidates.RecordedAsync(sena, consentStatus: "NotGiven");
        Guid open = await install.Positions.InStatusAsync(sena, PositionStatus.Open);
        Guid draft = await install.Positions.InStatusAsync(sena, PositionStatus.Draft);
        Guid closed = await install.Positions.InStatusAsync(sena, PositionStatus.Closed);

        ApiResult added = await candidates.AddApplicationAsync(sena, candidate, open);

        added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        JsonElement application = added.Json.GetProperty("applications").EnumerateArray().ShouldHaveSingleItem();
        application.GetProperty("positionId").GetGuid().ShouldBe(open);
        application.GetProperty("positionTitle").GetString().ShouldBe("Backend Developer");
        application.GetProperty("stage").GetString().ShouldBe("Screening");
        application.GetProperty("appliedAt").GetDateTimeOffset().ShouldBe(install.Clock.GetUtcNow());
        JsonElement masked = (await candidates.PositionApplicationsAsync(sena, open)).Json.GetProperty("applications").EnumerateArray().ShouldHaveSingleItem();
        (masked.GetProperty("candidateBusinessId").GetString(), masked.GetProperty("stage").GetString(), masked.GetProperty("masked").GetBoolean()).ShouldBe(("A-0001", "Screening", true));

        (await candidates.AddApplicationAsync(sena, candidate, open)).Code.ShouldBe("applications.already-applied");
        (await candidates.AddApplicationAsync(sena, candidate, draft)).Code.ShouldBe("applications.position-not-open");
        (await candidates.AddApplicationAsync(sena, candidate, closed)).Code.ShouldBe("applications.position-not-open");
        (await candidates.AddApplicationAsync(sena, candidate, Guid.NewGuid())).Status.ShouldBe(HttpStatusCode.NotFound);
        (await candidates.ApplicationsAsync()).Count.ShouldBe(1);
        ApplicationChangeRecord record = (await candidates.ApplicationRecordsAsync()).ShouldHaveSingleItem();
        (record.Kind, record.CandidateId, record.PositionId, record.NewStage, record.ActorUserId).ShouldBe((ApplicationChangeKind.Created, candidate, open, ApplicationStage.Screening, install.Specialist.Id));
    }

    [Fact]
    public async Task AC6_a_retention_end_today_can_still_be_added_and_once_passed_it_is_refused_and_shown_as_ended()
    {
        (PositionInstall install, CandidateApi candidates) = await InstallAsync(postgres.NewInstallation());
        await using PositionInstall disposing = install;
        string sena = await install.TokenAsync("sena@acme.test");
        Guid endsTomorrow = await candidates.RecordedAsync(sena, fullName: "Ends tomorrow", retentionEndsOn: CandidateApi.Iso(candidates.Today.AddDays(1)));
        Guid alsoEndsTomorrow = await candidates.RecordedAsync(sena, fullName: "Also ends tomorrow", retentionEndsOn: CandidateApi.Iso(candidates.Today.AddDays(1)));
        Guid first = await install.Positions.InStatusAsync(sena, PositionStatus.Open);

        install.Clock.Advance(TimeSpan.FromDays(1)); // their last day
        sena = await install.TokenAsync("sena@acme.test");
        (await candidates.AddApplicationAsync(sena, endsTomorrow, first)).Status.ShouldBe(HttpStatusCode.OK);

        install.Clock.Advance(TimeSpan.FromDays(1)); // the day after
        sena = await install.TokenAsync("sena@acme.test");
        (await candidates.AddApplicationAsync(sena, alsoEndsTomorrow, first)).Code.ShouldBe("applications.retention-ended");
        (await candidates.GetAsync(sena, alsoEndsTomorrow)).Json.GetProperty("retentionEnded").GetBoolean().ShouldBeTrue();
        (await candidates.ListAsync(sena)).Json.GetProperty("candidates").EnumerateArray().ShouldAllBe(c => c.GetProperty("retentionEnded").GetBoolean());
        (await candidates.ApplicationsAsync()).ShouldHaveSingleItem().CandidateId.ShouldBe(endsTomorrow);
    }

    [Fact]
    public async Task AC9_records_and_logs_hold_no_name_e_mail_phone_or_consent_date_and_logs_name_the_business_id()
    {
        var logs = new CapturingLoggerProvider();
        (PositionInstall install, CandidateApi candidates) = await InstallAsync(postgres.NewInstallation(), logs);
        await using PositionInstall disposing = install;
        string sena = await install.TokenAsync("sena@acme.test");
        const string Name = "Zümrüt Gizlisoy";
        const string Email = "zumrut.gizlisoy@private.test";
        const string Phone = "+90 532 987 65 43";
        DateOnly consentDate = candidates.Today.AddDays(-17);
        DateOnly consentChangeDate = candidates.Today.AddDays(-5); // distinct and past: today's date can't be searched for, timestamps hold it
        Guid position = await install.Positions.InStatusAsync(sena, PositionStatus.Open);

        ApiResult recorded = await candidates.RecordAsync(sena, fullName: Name, email: Email, phone: Phone, consentDate: CandidateApi.Iso(consentDate));
        Guid id = recorded.Json.GetProperty("id").GetGuid();
        await candidates.RecordAsync(sena, fullName: Name, email: "zumrut.gizlisoy-private.test", phone: Phone); // refused
        (await candidates.ConsentAsync(sena, id, "Withdrawn", CandidateApi.Iso(consentChangeDate), await candidates.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);
        await candidates.ConsentAsync(sena, id, "Given", CandidateApi.Iso(consentChangeDate), 1); // refused: changed meanwhile
        await candidates.AddApplicationAsync(sena, id, position);
        await candidates.AddApplicationAsync(sena, id, position); // refused: already applied

        (await candidates.CandidateRecordsAsync()).Count.ShouldBe(2); // created, consent; refused ones wrote none
        (await candidates.ApplicationRecordsAsync()).Count.ShouldBe(1);
        string[] lines = [.. logs.Lines];
        lines.ShouldContain(l => l.Contains($"Candidate {id} recorded", StringComparison.Ordinal));
        lines.ShouldNotContain(l => l.Contains("A-0001", StringComparison.Ordinal), "the internal id, never the business id (plan 0024, fix round 1)");
        string[] dates = [.. new[] { consentDate, consentChangeDate }.SelectMany(DateForms)];
        foreach (string secret in new[] { Name, "Zümrüt", "Gizlisoy", "gizlisoy", Email, "private.test", Phone, "987 65 43", "905329876543" }.Concat(dates))
        {
            lines.Where(l => l.Contains(secret, StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty($"no log line holds {secret}");
        }
    }

    /// <summary>Every way a date given by the candidate could be printed: ISO, invariant, this machine's culture, Turkish and English.</summary>
    private static IEnumerable<string> DateForms(DateOnly date) =>
        new[]
        {
            CandidateApi.Iso(date),
            date.ToString(CultureInfo.InvariantCulture),
            date.ToString(CultureInfo.CurrentCulture),
            date.ToString(CultureInfo.GetCultureInfo("tr-TR")),
            date.ToString(CultureInfo.GetCultureInfo("en-GB")),
            date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
        }.Distinct();
}
