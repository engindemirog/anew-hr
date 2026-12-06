using System.Net;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.CandidateSummaries;

/// <summary>
/// Spec 0019, AC-5 through the API (S2, S4, S5): another position's Hiring Manager and another organization do not find the
/// summary (as an unknown id); Administrators and Employees are refused before any lookup; no answer to any role holds the
/// candidate's name, e-mail or phone or a CV phrase outside an accepted passage; no log line holds a passage, note or
/// question.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CandidateSummaryAccessEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AC5_another_Hiring_Manager_and_another_organization_do_not_find_it_and_Admin_and_Employee_are_refused_before_any_lookup()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var summaries = new SummaryApi(install);
        MatchInstall.Ready ready = await summaries.SeededAsync();

        foreach (string email in new[] { "oya@acme.test", "gizem@globex.test", "gani@globex.test" })
        {
            string token = await install.TokenAsync(email);
            foreach (Guid id in new[] { ready.Application, Guid.NewGuid() })
            {
                ApiResult notFound = await summaries.GetAsync(token, id);
                (notFound.Status, notFound.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), email);
                notFound.Body.ShouldNotContain("blocks");
            }
        }

        foreach (string email in new[] { "ada@acme.test", "emre@acme.test" })
        {
            string token = await install.TokenAsync(email);
            foreach (Guid id in new[] { ready.Application, Guid.NewGuid() })
            {
                ApiResult refused = await summaries.GetAsync(token, id);
                (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), email);
            }
        }

        (await summaries.GetAsync(null, ready.Application)).Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AC5_no_answer_to_any_role_holds_the_candidate_s_identity_or_an_unquoted_CV_phrase_and_no_log_line_holds_evidence_notes_or_questions()
    {
        await using MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var summaries = new SummaryApi(install);
        MatchInstall.Ready ready = await summaries.SeededAsync();
        string[] identity =
        [
            SyntheticCvs.Oliver.FullName, SyntheticCvs.Oliver.Email, SyntheticCvs.Oliver.Phone, new string([.. SyntheticCvs.Oliver.Phone.Where(char.IsDigit)]),
            .. SyntheticCvs.Oliver.FullName.Split(' ', '-').Where(part => part.Length > 2),
        ];
        install.Logs.Lines.Clear();

        foreach (string email in new[] { "sena@acme.test", "mert@acme.test", "hilal@acme.test" })
        {
            ApiResult view = await summaries.GetAsync(await install.TokenAsync(email), ready.Application);
            view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
            IReadOnlyList<string> strings = ComparisonApi.Strings(view.Json);
            strings.ShouldContain(MatchInstall.PipelinePassage, "an accepted passage is shown");
            foreach (string value in strings)
            {
                value.ShouldNotContain(MatchInstall.HistoryPassage, Case.Insensitive, "no accepted passage quotes the work history");
                value.ShouldNotContain("Northwind", Case.Insensitive);
                foreach (string part in identity)
                {
                    value.ShouldNotContain(part, Case.Insensitive, $"{email}: {value}");
                }
            }
        }

        string logs = install.LogText();
        foreach (string absent in identity.Concat([MatchInstall.PipelinePassage, KitApi.FirstQuestion, KitApi.FirstListenFor, SummaryApi.SenaNote, SummaryApi.HilalNote, SummaryApi.HumanNote]))
        {
            logs.ShouldNotContain(absent, Case.Insensitive);
        }
    }
}
