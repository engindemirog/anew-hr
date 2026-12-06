using System.Net;
using System.Text;
using AnewHr.Domain.Engine;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.MatchAssessments;

/// <summary>
/// Spec 0016, AC-7 and AC-9 through the API: who reads and who writes, another organization's application not found, the
/// raw bodies (business id only: no name, e-mail or phone), the stored bytes (no CV words in the clear) and the logs (ids
/// and figures only).
/// </summary>
[Trait("Category", "Integration")]
public sealed class MatchAssessmentAccessTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly string[] Identity =
    [
        SyntheticCvs.Oliver.FullName, "Oliver", "Brennan", SyntheticCvs.Oliver.Email, SyntheticCvs.Oliver.Phone, "+44 20 7946", "(212) 555-0147", "oliver_codes",
    ];

    [Fact]
    public async Task AC7_the_position_s_Hiring_Manager_reads_verdicts_and_passages_and_cannot_assess_or_record_a_human_verdict()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid assessment = MatchInstall.AssessmentId(await install.AssessedAsync(sena, ready.Application));

        ApiResult read = await install.GetAsync(hilal, ready.Application);
        ApiResult assess = await install.AssessAsync(hilal, ready.Application);
        ApiResult verdict = await install.HumanVerdictAsync(hilal, assessment, ready.CriterionIds[0], "Met", "Checked by a person.");

        read.Status.ShouldBe(HttpStatusCode.OK, read.Body);
        MatchInstall.Rows(read)[0].GetProperty("passages")[0].GetProperty("text").GetString().ShouldBe(MatchInstall.PipelinePassage);
        (assess.Status, assess.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"));
        (verdict.Status, verdict.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"));
        install.Provider.Calls.ShouldBe(1);
        (await install.HumanVerdictsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task AC7_another_position_s_Hiring_Manager_and_another_organization_do_not_find_it_and_Admin_and_Employee_are_refused()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid assessment = MatchInstall.AssessmentId(await install.AssessedAsync(sena, ready.Application));

        string oya = await install.TokenAsync("oya@acme.test");
        string gizem = await install.TokenAsync("gizem@globex.test");
        string gani = await install.TokenAsync("gani@globex.test");
        (await install.GetAsync(oya, ready.Application)).Code.ShouldBe("not-found");
        (await install.GetAsync(gani, ready.Application)).Code.ShouldBe("not-found");
        foreach (ApiResult notFound in new[]
                 {
                     await install.GetAsync(gizem, ready.Application),
                     await install.AssessAsync(gizem, ready.Application),
                     await install.HumanVerdictAsync(gizem, assessment, ready.CriterionIds[0], "Met", "Checked by a person."),
                 })
        {
            (notFound.Status, notFound.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), notFound.Body);
        }

        foreach (string email in new[] { "ada@acme.test", "emre@acme.test" })
        {
            string token = await install.TokenAsync(email);
            foreach (ApiResult refused in new[]
                     {
                         await install.GetAsync(token, ready.Application),
                         await install.AssessAsync(token, ready.Application),
                         await install.HumanVerdictAsync(token, assessment, ready.CriterionIds[0], null, null),
                     })
            {
                (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), email);
            }
        }

        foreach (ApiResult anonymous in new[] { await install.GetAsync(null, ready.Application), await install.AssessAsync(null, ready.Application) })
        {
            anonymous.Status.ShouldBe(HttpStatusCode.Unauthorized);
        }

        install.Provider.Calls.ShouldBe(1);
        (await install.StoredAsync()).Count.ShouldBe(1);
        (await install.HumanVerdictsAsync()).ShouldBeEmpty();
    }

    /// <summary>A phrase of the masked CV that no accepted passage of the replayed answers holds (AC-7).</summary>
    private const string UnquotedPhrase = "tuned the slowest queries";

    [Fact]
    public async Task AC7_no_matrix_body_for_HR_or_the_Hiring_Manager_holds_a_CV_phrase_outside_the_accepted_passages()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        string[] page = [.. SyntheticCvs.EnglishPage, "Also tuned the slowest queries of the reporting warehouse every quarter."];
        MatchInstall.Ready ready = await install.ReadyAsync(sena, cv: SyntheticPdf.Text(page));

        ApiResult assessed = await install.AssessedAsync(sena, ready.Application);
        ApiResult recorded = await install.HumanVerdictAsync(mert, MatchInstall.AssessmentId(assessed), ready.CriterionIds[0], "Met", "Checked by a person.");
        ApiResult[] bodies = [assessed, recorded, await install.GetAsync(sena, ready.Application), await install.GetAsync(mert, ready.Application), await install.GetAsync(hilal, ready.Application)];

        install.DataSent().GetProperty("cvPages")[0].GetProperty("text").GetString().ShouldNotBeNull().ShouldContain(UnquotedPhrase, Case.Sensitive, "the phrase is in the masked text the engine read");
        MatchInstall.Typical.ShouldNotContain(UnquotedPhrase, Case.Insensitive);
        foreach (ApiResult body in bodies)
        {
            body.Status.ShouldBe(HttpStatusCode.OK, body.Body);
            body.Body.ShouldContain(MatchInstall.PipelinePassage);
            body.Body.ShouldNotContain(UnquotedPhrase, Case.Insensitive);
            body.Body.ShouldNotContain("reporting warehouse", Case.Insensitive);
        }
    }

    [Fact]
    public async Task AC7_an_explanation_quoting_the_CV_outside_its_passages_is_asked_again_and_never_reaches_any_role_s_body()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string mert = await install.TokenAsync("mert@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        string[] page = [.. SyntheticCvs.EnglishPage, "Also tuned the slowest queries of the reporting warehouse every quarter."];
        MatchInstall.Ready ready = await install.ReadyAsync(sena, cv: SyntheticPdf.Text(page));
        string quoting = MatchInstall.Answer(
            (1, "met", "Built a streaming pipeline with Kafka and Spark.", [MatchInstall.PipelinePassage]),
            (2, "notMet", "Also tuned the slowest queries of the reporting warehouse, yet about five years are listed.", [MatchInstall.HistoryPassage]),
            (3, "met", "Python is listed among the skills.", [MatchInstall.SkillsPassage]));

        // Three quoting answers: an invalid answer, nothing stored.
        foreach (int _ in Enumerable.Range(0, 3))
        {
            install.Provider.Script.Enqueue(quoting);
        }

        ApiResult refused = await install.AssessAsync(sena, ready.Application);
        ApiResult[] afterRefusal = [refused, await install.GetAsync(sena, ready.Application), await install.GetAsync(mert, ready.Application), await install.GetAsync(hilal, ready.Application)];

        // One quoting answer, then a clean one: only the clean one is stored and shown.
        install.Provider.Script.Enqueue(quoting);
        install.Provider.Script.Enqueue(MatchInstall.Typical);
        ApiResult assessed = await install.AssessAsync(sena, ready.Application);
        ApiResult recorded = await install.HumanVerdictAsync(mert, MatchInstall.AssessmentId(assessed), ready.CriterionIds[1], "NotMet", "Checked by a person.");
        ApiResult[] afterAnswer = [assessed, recorded, await install.GetAsync(sena, ready.Application), await install.GetAsync(mert, ready.Application), await install.GetAsync(hilal, ready.Application)];

        install.DataSent().GetProperty("cvPages")[0].GetProperty("text").GetString().ShouldNotBeNull().ShouldContain(UnquotedPhrase, Case.Sensitive, "the phrase is in the masked text the engine read");
        foreach (ApiResult body in afterRefusal.Concat(afterAnswer))
        {
            body.Body.ShouldNotContain(UnquotedPhrase, Case.Insensitive);
            body.Body.ShouldNotContain("reporting warehouse", Case.Insensitive);
        }

        (refused.Status, refused.Code).ShouldBe((HttpStatusCode.ServiceUnavailable, "engine-unavailable"));
        refused.Json.GetProperty("reason").GetString().ShouldBe("InvalidAnswer");
        install.Provider.Calls.ShouldBe(5);
        (await install.EngineCallsAsync()).Select(d => (d.Outcome, d.Attempts)).ShouldBe([(EngineOutcome.InvalidAnswer, 3), (EngineOutcome.Succeeded, 2)]);
        (await install.StoredAsync()).Count.ShouldBe(1);

        foreach (ApiResult body in afterRefusal.Skip(1).Concat(afterAnswer))
        {
            body.Status.ShouldBe(HttpStatusCode.OK, body.Body);
        }

        MatchInstall.Rows(afterAnswer[^1])[1].GetProperty("explanation").GetString().ShouldBe("About five years of data engineering are listed.");
    }

    [Fact]
    public async Task AC9_bodies_name_the_candidate_by_business_id_only_the_stored_words_are_sealed_and_the_logs_hold_no_CV_word_or_note()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        string hilal = await install.TokenAsync("hilal@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        ApiResult assessed = await install.AssessedAsync(sena, ready.Application);
        const string Note = "Confirmed the Kafka work on a reference call.";
        ApiResult recorded = await install.HumanVerdictAsync(sena, MatchInstall.AssessmentId(assessed), ready.CriterionIds[1], "Uncertain", Note);
        ApiResult read = await install.GetAsync(hilal, ready.Application);

        foreach (ApiResult body in new[] { assessed, recorded, read })
        {
            body.Status.ShouldBe(HttpStatusCode.OK, body.Body);
            foreach (string absent in Identity)
            {
                body.Body.ShouldNotContain(absent, Case.Insensitive);
            }

            body.Body.ShouldContain(MatchInstall.PipelinePassage);
        }

        foreach (byte[] sealedBytes in (await install.EvidenceAsync()).Select(e => e.Sealed))
        {
            string asText = Encoding.UTF8.GetString(sealedBytes) + Encoding.Latin1.GetString(sealedBytes);
            foreach (string phrase in new[] { "streaming pipeline", "Kafka", "Python", "five years" })
            {
                asText.ShouldNotContain(phrase);
            }
        }

        string logs = install.LogText();
        foreach (string absent in Identity.Concat(["streaming pipeline", "Kafka", "Python, SQL", "Northwind", "five years", Note, "Reference call"]))
        {
            logs.ShouldNotContain(absent, Case.Insensitive);
        }
    }
}
