using System.Net;
using System.Text.Json;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Spec 0019's Candidate summary over spec 0018's install: the read, a seeded application with an assessment, a human
/// verdict, kit questions (one accepted, two left undecided) and two interviewers' scorecards (Sena's replaced once), and the
/// row count of every table. Synthetic people only.
/// </summary>
public sealed class SummaryApi(MatchInstall install)
{
    /// <summary>Sena's first scorecard note on criterion 1, replaced by her second scorecard.</summary>
    public const string ReplacedNote = "First version of the note, replaced later.";

    public const string SenaNote = "Named the pipeline's daily volume and its peak.";

    public const string HilalNote = "Could not say how the pipeline was measured.";

    public const string HumanNote = "Python shown in the take-home task.";

    /// <summary>Every table's row count, read as the owner: a read must leave each one as it was.</summary>
    private const string RowCountsSql =
        """
        SELECT string_agg(x, E'\n' ORDER BY x) FROM (
            SELECT c.relname || ' ' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM public.%I', c.relname), false, true, '')))[1]::text
            FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r'
        ) s(x)
        """;

    public KitApi Kits { get; } = new(install);

    public static string Url(Guid applicationId) => $"{PipelineApi.Url}/{applicationId}/candidate-summary";

    public Task<ApiResult> GetAsync(string? token, Guid applicationId) => install.Auth.SendAsync(HttpMethod.Get, Url(applicationId), accessToken: token);

    public async Task<string> RowCountsAsync() => (await TestIdentities.ReadAsync(TestIdentities.OwnerOf(install.ConnectionString), RowCountsSql)).Single();

    /// <summary>
    /// Criterion 1 and 2 <i>Uncertain</i>, criterion 3 <i>Met</i> overruled to <i>Not met</i> by Mert; the first suggestion
    /// accepted; Sena's scorecard (Met on criterion 1) replaced by one with Met and a note, Hilal's with Not met on criterion 1.
    /// </summary>
    public async Task<MatchInstall.Ready> SeededAsync(string? retentionEndsOn = "next-year")
    {
        string sena = await install.TokenAsync("sena@acme.test");
        MatchInstall.Ready ready = await install.ReadyAsync(sena, retentionEndsOn: retentionEndsOn);
        Guid[] suggestions = KitApi.SuggestionIds(await Kits.SuggestedAsync(sena, ready.Application));
        (await Kits.AcceptAsync(sena, suggestions[0])).Status.ShouldBe(HttpStatusCode.OK);
        ApiResult card = await install.GetAsync(sena, ready.Application);
        string mert = await install.TokenAsync("mert@acme.test");
        (await install.HumanVerdictAsync(mert, MatchInstall.AssessmentId(card), ready.CriterionIds[2], "NotMet", HumanNote)).Status.ShouldBe(HttpStatusCode.OK);

        ApiResult first = await Kits.SubmitAsync(
            sena, ready.Application, Kits.Today, null, (ready.CriterionIds[0], "Met", ReplacedNote), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null));
        first.Status.ShouldBe(HttpStatusCode.OK, first.Body);
        ApiResult second = await Kits.SubmitAsync(
            sena, ready.Application, Kits.Today, first.Json.GetProperty("myScorecardId").GetGuid(),
            (ready.CriterionIds[0], "Met", SenaNote), (ready.CriterionIds[1], "StillUnclear", null), (ready.CriterionIds[2], "NotCovered", null));
        second.Status.ShouldBe(HttpStatusCode.OK, second.Body);
        ApiResult hilal = await Kits.SubmitAsync(
            await install.TokenAsync("hilal@acme.test"), ready.Application, Kits.Today, null,
            (ready.CriterionIds[0], "NotMet", HilalNote), (ready.CriterionIds[1], "NotCovered", null), (ready.CriterionIds[2], "NotCovered", null));
        hilal.Status.ShouldBe(HttpStatusCode.OK, hilal.Body);
        return ready;
    }

    public static JsonElement[] Blocks(ApiResult view) => [.. view.Json.GetProperty("blocks").EnumerateArray()];
}
