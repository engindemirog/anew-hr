using System.Net;
using AnewHr.IntegrationTests.Support;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.MatchAssessments;

/// <summary>
/// Spec 0017, AC-5 through the API (S2, S4, S5): HR and the position's Hiring Manager read the same comparison; another
/// Hiring Manager and another organization do not find it; Administrators and Employees are refused before any lookup or
/// validation; no answer to any role holds a candidate's name, e-mail or phone, or a CV phrase outside an accepted passage.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ComparisonAccessEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    /// <summary>A phrase of the masked CV that no accepted passage of the replayed answers holds.</summary>
    private const string UnquotedPhrase = "tuned the slowest queries";

    private static async Task<(MatchInstall Install, ComparisonApi Comparison, Guid Position, Guid[] Apps)> ReadyAsync(PostgresFixture postgres)
    {
        MatchInstall install = await MatchInstall.CreateAsync(postgres.NewInstallation());
        var comparison = new ComparisonApi(install);
        string sena = await install.TokenAsync("sena@acme.test");
        (Guid position, Guid[] criteria) = await comparison.PositionAsync(sena);
        byte[] cv = SyntheticPdf.Text([.. SyntheticCvs.EnglishPage, "Also tuned the slowest queries of the reporting warehouse every quarter."]);
        Guid[] apps = new Guid[3];
        for (int i = 0; i < apps.Length; i++)
        {
            apps[i] = (await comparison.ApplicationAsync(sena, position, i, file: cv)).Application;
        }

        Guid assessed = MatchInstall.AssessmentId(await install.AssessedAsync(sena, apps[0], ComparisonApi.Typical));
        await install.AssessedAsync(sena, apps[1], ComparisonApi.Swapped);
        (await install.HumanVerdictAsync(sena, assessed, criteria[1], "NotMet", "The pipeline was a batch job, said in the interview.")).Status.ShouldBe(HttpStatusCode.OK);
        return (install, comparison, position, apps);
    }

    [Fact]
    public async Task AC5_the_position_s_Hiring_Manager_reads_exactly_what_HR_reads()
    {
        (MatchInstall install, ComparisonApi comparison, Guid position, Guid[] apps) = await ReadyAsync(postgres);
        await using MatchInstall _ = install;

        ApiResult hr = await comparison.CompareAsync(await install.TokenAsync("sena@acme.test"), position, apps);
        ApiResult manager = await comparison.CompareAsync(await install.TokenAsync("mert@acme.test"), position, apps);
        ApiResult hilal = await comparison.CompareAsync(await install.TokenAsync("hilal@acme.test"), position, apps);

        hr.Status.ShouldBe(HttpStatusCode.OK, hr.Body);
        hilal.Status.ShouldBe(HttpStatusCode.OK, hilal.Body);
        hilal.CacheControl.ShouldBe("no-store");
        hilal.Body.ShouldBe(hr.Body, "verdicts, passages, explanations and human verdicts as HR reads them");
        manager.Body.ShouldBe(hr.Body);
        hilal.Body.ShouldContain(MatchInstall.PipelinePassage);
        hilal.Body.ShouldContain("Sena Specialist", Case.Sensitive, "the human verdict's author");
    }

    [Fact]
    public async Task AC5_another_Hiring_Manager_and_another_organization_do_not_find_it_and_Admin_and_Employee_are_refused_before_any_lookup()
    {
        (MatchInstall install, ComparisonApi comparison, Guid position, Guid[] apps) = await ReadyAsync(postgres);
        await using MatchInstall _ = install;

        foreach (string email in new[] { "oya@acme.test", "gizem@globex.test", "gani@globex.test" })
        {
            ApiResult notFound = await comparison.CompareAsync(await install.TokenAsync(email), position, apps);
            (notFound.Status, notFound.Code).ShouldBe((HttpStatusCode.NotFound, "not-found"), email);
            notFound.Body.ShouldNotContain("columns");
        }

        foreach (string email in new[] { "ada@acme.test", "emre@acme.test" })
        {
            string token = await install.TokenAsync(email);
            foreach (ApiResult refused in new[]
                     {
                         await comparison.CompareAsync(token, position, apps),
                         await comparison.CompareAsync(token, position, apps[0]),
                         await comparison.CompareAsync(token, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
                         await comparison.CompareRawAsync(token, position, "x", "x"),
                     })
            {
                (refused.Status, refused.Code).ShouldBe((HttpStatusCode.Forbidden, "auth.forbidden"), email);
            }
        }

        (await comparison.CompareAsync(null, position, apps)).Status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AC5_no_answer_to_any_role_holds_a_candidate_s_name_e_mail_phone_or_a_CV_phrase_outside_the_accepted_passages()
    {
        (MatchInstall install, ComparisonApi comparison, Guid position, Guid[] apps) = await ReadyAsync(postgres);
        await using MatchInstall _ = install;
        string[] identity =
        [
            .. ComparisonApi.People.Take(3).SelectMany(p => new[] { p.FullName, p.Email, p.Phone, new string([.. p.Phone.Where(char.IsDigit)]) }),
            .. ComparisonApi.People.Take(3).SelectMany(p => p.FullName.Split(' ', '-')).Where(part => part.Length > 2),
            "oliver_codes",
        ];

        install.DataSent().GetProperty("cvPages")[0].GetProperty("text").GetString().ShouldNotBeNull().ShouldContain(UnquotedPhrase, Case.Sensitive, "the phrase is in the masked text the engine read");
        foreach (string email in new[] { "sena@acme.test", "mert@acme.test", "hilal@acme.test" })
        {
            ApiResult view = await comparison.CompareAsync(await install.TokenAsync(email), position, apps);
            view.Status.ShouldBe(HttpStatusCode.OK, view.Body);
            IReadOnlyList<string> strings = ComparisonApi.Strings(view.Json);
            strings.ShouldContain(MatchInstall.PipelinePassage);
            foreach (string value in strings)
            {
                value.ShouldNotContain(UnquotedPhrase, Case.Insensitive);
                value.ShouldNotContain("reporting warehouse", Case.Insensitive);
                foreach (string part in identity)
                {
                    value.ShouldNotContain(part, Case.Insensitive, $"{email}: {value}");
                }
            }
        }
    }
}
