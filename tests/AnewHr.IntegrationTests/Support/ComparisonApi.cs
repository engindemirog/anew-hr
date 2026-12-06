using System.Net;
using System.Text.Json;
using AnewHr.Domain.Recruiting;
using AnewHr.UnitTests.CandidateCvs.Fixtures;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Spec 0017's comparison over spec 0016's installation (<see cref="MatchInstall"/>): an Open position whose criteria are
/// given out of type order with one removed, several synthetic candidates applying with the English synthetic CV, and the
/// comparison read. Every person and CV is synthetic.
/// </summary>
public sealed class ComparisonApi(MatchInstall install)
{
    /// <summary>The criteria as added (type, text); the third is removed before the position opens.</summary>
    public static readonly (string Type, string Text)[] Added =
    [
        ("Preferred", "Python"),
        ("Required", "Streaming data pipelines"),
        ("Required", "A criterion removed before opening"),
        ("Required", "10+ years of data engineering"),
    ];

    /// <summary>The usual answer for the three current criteria in the position's order: Python met, Streaming met, 10+ years not met.</summary>
    public static string Typical => MatchInstall.Answer(
        (1, "met", "Python is listed among the skills.", [MatchInstall.SkillsPassage]),
        (2, "met", "Built a streaming pipeline with Kafka and Spark.", [MatchInstall.PipelinePassage]),
        (3, "notMet", "About five years of data engineering are listed.", [MatchInstall.HistoryPassage]));

    /// <summary>The same three rows with the verdicts turned round.</summary>
    public static string Swapped => MatchInstall.Answer(
        (1, "notMet", "Python is not shown in a project.", [MatchInstall.SkillsPassage]),
        (2, "notMet", "The pipeline was batch, not streaming.", [MatchInstall.PipelinePassage]),
        (3, "met", "The listed roles add up to more than ten years.", [MatchInstall.HistoryPassage]));

    /// <summary>Four synthetic people; one per application.</summary>
    public static readonly SyntheticPerson[] People =
    [
        SyntheticCvs.Oliver,
        SyntheticCvs.Ayse,
        SyntheticCvs.Isik,
        new("Mira Castellano-Voss", "mira.cv@example.test", "+34 600 000 111"),
        new("Tobias Lindqvist-Ek", "tobias.le@example.test", "+46 70 000 22 33"),
    ];

    public static string Url(Guid positionId, params string[] applications) =>
        $"{PositionApi.Url}/{positionId}/comparison" + (applications.Length == 0 ? string.Empty : "?" + string.Join("&", applications.Select(a => $"applications={Uri.EscapeDataString(a)}")));

    public Task<ApiResult> CompareAsync(string? token, Guid positionId, params Guid[] applications) =>
        CompareRawAsync(token, positionId, [.. applications.Select(a => a.ToString())]);

    public Task<ApiResult> CompareRawAsync(string? token, Guid positionId, params string[] applications) =>
        install.Auth.SendAsync(HttpMethod.Get, Url(positionId, applications), accessToken: token);

    /// <summary>An Open position naming <paramref name="hiringManagerId"/> (Hilal by default) with <see cref="Added"/> less the removed one; answers it and its current criterion ids.</summary>
    public async Task<(Guid Position, Guid[] CriterionIds)> PositionAsync(string hrToken, Guid? hiringManagerId = null)
    {
        PositionApi positions = install.Positions.Positions;
        Guid position = await positions.InStatusAsync(hrToken, PositionStatus.Draft, hiringManagerId ?? install.Positions.Hilal.Id);
        foreach ((string type, string text) in Added)
        {
            ApiResult added = await positions.AddCriterionAsync(hrToken, position, await positions.VersionAsync(hrToken, position), text, type);
            added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        }

        Guid[] all = await positions.CriterionIdsAsync(hrToken, position);
        ApiResult removed = await positions.RemoveCriterionAsync(hrToken, position, all[2], await positions.VersionAsync(hrToken, position));
        removed.Status.ShouldBe(HttpStatusCode.OK, removed.Body);
        ApiResult opened = await positions.ChangeStatusAsync(hrToken, position, "open", await positions.VersionAsync(hrToken, position));
        opened.Status.ShouldBe(HttpStatusCode.OK, opened.Body);
        return (position, await positions.CriterionIdsAsync(hrToken, position));
    }

    /// <summary>The n-th synthetic person applying to the position with the English synthetic CV (none when <paramref name="cv"/> is false); answers the application and the candidate and CV ids.</summary>
    public async Task<(Guid Application, Guid Candidate, Guid? Cv)> ApplicationAsync(string hrToken, Guid positionId, int person, bool cv = true, string? retentionEndsOn = "next-year", byte[]? file = null)
    {
        SyntheticPerson who = People[person];
        Guid application = await install.Pipeline.ApplicationAsync(hrToken, positionId, fullName: who.FullName, email: who.Email, phone: who.Phone, retentionEndsOn: retentionEndsOn);
        Guid candidate = (await install.Pipeline.StoredAsync(application)).CandidateId;
        return (application, candidate, cv ? await install.Cvs.UploadedAsync(hrToken, candidate, file ?? SyntheticCvs.EnglishPdf()) : null);
    }

    public static JsonElement[] Columns(ApiResult view) => [.. view.Json.GetProperty("columns").EnumerateArray()];

    public static JsonElement Column(ApiResult view, Guid application) => Columns(view).Single(c => c.GetProperty("applicationId").GetGuid() == application);

    /// <summary>Every string value of a JSON answer, decoded (Known traps: a raw-body search misses escaped text).</summary>
    public static IReadOnlyList<string> Strings(JsonElement element)
    {
        List<string> found = [];
        void Walk(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.String:
                    found.Add(e.GetString()!);
                    break;
                case JsonValueKind.Object:
                    foreach (JsonProperty p in e.EnumerateObject())
                    {
                        found.Add(p.Name);
                        Walk(p.Value);
                    }

                    break;
                case JsonValueKind.Array:
                    foreach (JsonElement item in e.EnumerateArray())
                    {
                        Walk(item);
                    }

                    break;
            }
        }

        Walk(element);
        return found;
    }

    /// <summary>Every property name used anywhere in a JSON answer.</summary>
    public static IReadOnlySet<string> PropertyNames(JsonElement element)
    {
        HashSet<string> names = [];
        void Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty p in e.EnumerateObject())
                {
                    names.Add(p.Name);
                    Walk(p.Value);
                }
            }
            else if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in e.EnumerateArray())
                {
                    Walk(item);
                }
            }
        }

        Walk(element);
        return names;
    }
}
