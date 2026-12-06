using System.Net;
using System.Text.Json;
using AnewHr.Domain.CandidateEngine;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// Spec 0018's endpoints over <see cref="MatchInstall"/>: an application assessed with criteria 1 and 2 <i>Uncertain</i>
/// and 3 <i>Met</i>, the interview kit, its suggestions and scorecards. Every question and note is synthetic.
/// </summary>
public sealed class KitApi(MatchInstall install)
{
    /// <summary>Criterion 1 and 2 Uncertain (one with a passage), criterion 3 Met.</summary>
    public static string TwoUncertain => MatchInstall.Answer(
        (1, "uncertain", "A pipeline is named, but not its scale.", [MatchInstall.PipelinePassage]),
        (2, "uncertain", "The years are not clear from the history.", []),
        (3, "met", "Python is listed among the skills.", [MatchInstall.SkillsPassage]));

    public const string FirstQuestion = "How much data moved through the pipeline on a busy day?";

    public const string FirstListenFor = "Names volumes, peaks and how they were measured.";

    /// <summary>Two questions for criterion 1, one for criterion 2.</summary>
    public static string Questions => JsonSerializer.Serialize(new
    {
        suggestions = new[]
        {
            new { criterionNumber = 1, question = FirstQuestion, listenFor = FirstListenFor },
            new { criterionNumber = 1, question = "Which failure in that pipeline taught you the most?", listenFor = "Describes a concrete failure and the fix." },
            new { criterionNumber = 2, question = "Which data roles did you hold before the current one?", listenFor = "Gives roles, years and the work done." },
        },
    });

    public static string KitUrl(Guid applicationId) => $"{PipelineApi.Url}/{applicationId}/interview-kit";

    public Task<ApiResult> GetAsync(string? token, Guid applicationId) => install.Auth.SendAsync(HttpMethod.Get, KitUrl(applicationId), accessToken: token);

    public Task<ApiResult> SuggestAsync(string? token, Guid applicationId) =>
        install.Auth.SendAsync(HttpMethod.Post, $"{PipelineApi.Url}/{applicationId}/interview-question-runs", new { }, token);

    public Task<ApiResult> AcceptAsync(string? token, Guid suggestionId, string? question = null, string? listenFor = null) =>
        install.Auth.SendAsync(HttpMethod.Post, $"/api/v1/interview-question-suggestions/{suggestionId}/accept", question is null && listenFor is null ? new { } : new { question, listenFor }, token);

    public Task<ApiResult> DismissAsync(string? token, Guid suggestionId) =>
        install.Auth.SendAsync(HttpMethod.Post, $"/api/v1/interview-question-suggestions/{suggestionId}/dismiss", new { }, token);

    public Task<ApiResult> AddAsync(string? token, Guid applicationId, Guid? criterionId, string? question, string? listenFor = null) =>
        install.Auth.SendAsync(HttpMethod.Post, $"{KitUrl(applicationId)}/questions", new { criterionId, question, listenFor }, token);

    public Task<ApiResult> RemoveAsync(string? token, Guid questionId) =>
        install.Auth.SendAsync(HttpMethod.Post, $"/api/v1/interview-kit/questions/{questionId}/removal", new { }, token);

    public Task<ApiResult> SubmitAsync(string? token, Guid applicationId, string interviewDate, Guid? replaces, params (Guid CriterionId, string Finding, string? Note)[] findings) =>
        install.Auth.SendAsync(
            HttpMethod.Post,
            $"{PipelineApi.Url}/{applicationId}/scorecards",
            new { interviewDate, replaces, findings = findings.Select(f => new { criterionId = f.CriterionId, finding = f.Finding, note = f.Note }) },
            token);

    public Task<ApiResult> ScorecardAsync(string? token, Guid scorecardId) => install.Auth.SendAsync(HttpMethod.Get, $"/api/v1/scorecards/{scorecardId}", accessToken: token);

    /// <summary>Assesses with <see cref="TwoUncertain"/> and asks for <see cref="Questions"/>; fails the test if refused.</summary>
    public async Task<ApiResult> SuggestedAsync(string hrToken, Guid applicationId, string? answer = null)
    {
        await install.AssessedAsync(hrToken, applicationId, TwoUncertain);
        install.Provider.Script.Enqueue(answer ?? Questions);
        ApiResult suggested = await SuggestAsync(hrToken, applicationId);
        suggested.Status.ShouldBe(HttpStatusCode.OK, suggested.Body);
        return suggested;
    }

    public static JsonElement[] Groups(ApiResult view) => [.. view.Json.GetProperty("criteria").EnumerateArray()];

    public static Guid[] SuggestionIds(ApiResult view) =>
        [.. Groups(view).SelectMany(g => g.GetProperty("suggestions").EnumerateArray()).Select(s => s.GetProperty("id").GetGuid())];

    public static Guid[] QuestionIds(ApiResult view) =>
        [.. Groups(view).SelectMany(g => g.GetProperty("questions").EnumerateArray()).Select(s => s.GetProperty("id").GetGuid())];

    /// <summary>Today on the installation's clock (spec 0008's fake clock).</summary>
    public string Today => DateOnly.FromDateTime(install.Positions.Clock.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public Task<List<InterviewQuestionRun>> RunsAsync() =>
        TestTenants.QueryAsync(install.Positions.Factory, c => c.InterviewQuestionRuns.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.Sequence).ToListAsync(MatchInstall.Ct));

    public Task<List<InterviewQuestionSuggestionText>> TextsAsync() =>
        TestTenants.QueryAsync(install.Positions.Factory, c => c.InterviewQuestionSuggestionTexts.IgnoreQueryFilters().AsNoTracking().ToListAsync(MatchInstall.Ct));

    public Task<List<InterviewQuestionDecision>> DecisionsAsync() =>
        TestTenants.QueryAsync(install.Positions.Factory, c => c.InterviewQuestionDecisions.IgnoreQueryFilters().AsNoTracking().ToListAsync(MatchInstall.Ct));

    public Task<List<InterviewKitQuestion>> KitQuestionsAsync() =>
        TestTenants.QueryAsync(install.Positions.Factory, c => c.InterviewKitQuestions.IgnoreQueryFilters().AsNoTracking().OrderBy(q => q.Sequence).ToListAsync(MatchInstall.Ct));

    public Task<List<InterviewScorecard>> ScorecardsAsync() =>
        TestTenants.QueryAsync(install.Positions.Factory, c => c.InterviewScorecards.IgnoreQueryFilters().AsNoTracking().OrderBy(s => s.Sequence).ToListAsync(MatchInstall.Ct));
}
