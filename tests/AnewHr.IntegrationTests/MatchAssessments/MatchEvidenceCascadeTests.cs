using System.Net;
using System.Text.Json;
using AnewHr.Domain.CandidateEngine;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.MatchAssessments;

/// <summary>
/// Spec 0016, AC-8 through the API: replacing or removing the CV deletes the words an assessment quoted from it in the
/// same statement (spec 0015's delete, <c>ON DELETE CASCADE</c>); the assessment's verdict record, the human verdicts
/// and the engine's audit entry stay, and the card says why nothing is shown.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MatchEvidenceCascadeTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData("replace", "CvReplaced")]
    [InlineData("remove", "CvRemoved")]
    public async Task AC8_replacing_or_removing_the_CV_deletes_the_quoted_words_and_keeps_the_record(string change, string state)
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena);
        Guid assessment = MatchInstall.AssessmentId(await install.AssessedAsync(sena, ready.Application));
        (await install.HumanVerdictAsync(sena, assessment, ready.CriterionIds[1], "Met", "Checked by a person.")).Status.ShouldBe(HttpStatusCode.OK);
        (await install.EvidenceAsync()).Count.ShouldBe(3);

        CvResult changed = change == "replace"
            ? await install.Cvs.ReplaceAsync(sena, ready.Candidate, ready.Cv!.Value, SyntheticCvs.TurkishPdf())
            : await install.Cvs.RemoveAsync(sena, ready.Candidate, ready.Cv!.Value);
        changed.Status.ShouldBe(HttpStatusCode.OK, changed.Text);

        (await install.EvidenceAsync()).ShouldBeEmpty();
        MatchAssessment kept = (await install.StoredAsync()).Single();
        kept.Rows.Select(r => r.EngineVerdict).ShouldBe([MatchVerdict.Met, MatchVerdict.NotMet, MatchVerdict.Met]);
        (await install.HumanVerdictsAsync()).Count.ShouldBe(1);
        (await install.EngineCallsAsync()).Count.ShouldBe(1);
        ApiResult read = await install.GetAsync(sena, ready.Application);
        read.Status.ShouldBe(HttpStatusCode.OK, read.Body);
        JsonElement shown = MatchInstall.Assessment(read);
        (shown.GetProperty("id").GetGuid(), shown.GetProperty("evidence").GetString()).ShouldBe((assessment, state));
        shown.GetProperty("rows").GetArrayLength().ShouldBe(0);
        shown.GetProperty("summary").ValueKind.ShouldBe(JsonValueKind.Null);
        read.Body.ShouldNotContain(MatchInstall.PipelinePassage);
        ApiResult late = await install.HumanVerdictAsync(sena, assessment, ready.CriterionIds[0], "Met", "Checked by a person.");
        (late.Status, late.Code).ShouldBe((HttpStatusCode.Conflict, "match.changed"));
        if (change == "replace")
        {
            (await install.AssessedAsync(sena, ready.Application)).Status.ShouldBe(HttpStatusCode.OK, "the new CV is assessed afresh");
        }
        else
        {
            read.Json.GetProperty("unavailable").GetString().ShouldBe("NoCv");
        }
    }
}
