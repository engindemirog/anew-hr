using System.Net;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>Calls the pipeline and application API (spec 0011) as the web app does, on a <see cref="PositionInstall"/>.</summary>
public sealed class PipelineApi(PositionInstall install)
{
    public const string Url = "/api/v1/applications";

    public const string Rationale = "Strong backend experience, matches the criteria.";

    public CandidateApi Candidates { get; } = new(install.Auth, install);

    public PositionInstall Install => install;

    public Task<ApiResult> PipelineAsync(string? accessToken, Guid positionId) =>
        install.Auth.SendAsync(HttpMethod.Get, $"{PositionApi.Url}/{positionId}/pipeline", accessToken: accessToken);

    public Task<ApiResult> GetAsync(string? accessToken, Guid id) => install.Auth.SendAsync(HttpMethod.Get, $"{Url}/{id}", accessToken: accessToken);

    /// <summary>Stands for "the first reason of the target stage's list" (spec 0020): a forward move as the screen sends it.</summary>
    public const string FirstReason = "(first reason of the target)";

    /// <summary>
    /// A move as sent. By default a forward move's reason is the first of <paramref name="toStage"/>'s list (none for a
    /// stage without one), so 0011's refusals stay what they were; pass <c>reason: null</c> for a step back.
    /// </summary>
    public Task<ApiResult> MoveAsync(string? accessToken, Guid id, string? toStage, uint? version, string? rationale = Rationale, string? reason = FirstReason)
    {
        if (reason == FirstReason)
        {
            reason = Enum.TryParse(toStage, out ApplicationStage to) && MoveReasons.For(to).Count > 0 ? MoveReasons.For(to)[0].ToString() : null;
        }

        return install.Auth.SendAsync(HttpMethod.Post, $"{Url}/{id}/moves", new { toStage, reason, rationale, version }, accessToken);
    }

    /// <summary>Spec 0020: a bulk move of the position's <paramref name="fromStage"/> as the Move several dialog sends it.</summary>
    public Task<ApiResult> MoveSeveralAsync(string? accessToken, Guid positionId, string? fromStage, IEnumerable<(Guid Id, uint Version)>? items, string? reason, string? note = null) =>
        install.Auth.SendAsync(
            HttpMethod.Post,
            $"{PositionApi.Url}/{positionId}/pipeline/moves",
            new { fromStage, items = items?.Select(i => new { applicationId = i.Id, version = i.Version }).ToArray(), reason, note },
            accessToken);

    /// <summary>The application's stage and version as its screen shows them.</summary>
    public async Task<(ApplicationStage Stage, uint Version)> StageAndVersionAsync(string accessToken, Guid id)
    {
        ApiResult application = await GetAsync(accessToken, id);
        application.Status.ShouldBe(HttpStatusCode.OK, application.Body);
        return (Enum.Parse<ApplicationStage>(application.Json.GetProperty("stage").GetString()!), application.Json.GetProperty("version").GetUInt32());
    }

    public Task<ApiResult> ArchiveAsync(string? accessToken, Guid id, string? reason, uint? version, string? rationale = Rationale) =>
        install.Auth.SendAsync(HttpMethod.Post, $"{Url}/{id}/archive", new { reason, rationale, version }, accessToken);

    public Task<ApiResult> RestoreAsync(string? accessToken, Guid id, uint? version, string? rationale = Rationale) =>
        install.Auth.SendAsync(HttpMethod.Post, $"{Url}/{id}/restore", new { rationale, version }, accessToken);

    public async Task<uint> VersionAsync(string accessToken, Guid id)
    {
        ApiResult application = await GetAsync(accessToken, id);
        application.Status.ShouldBe(HttpStatusCode.OK, application.Body);
        return application.Json.GetProperty("version").GetUInt32();
    }

    /// <summary>
    /// Moves through the API with the current version; fails the test if refused. Spec 0020: forward with the first
    /// reason of the target's list and the rationale as its note, back with the rationale and no reason.
    /// </summary>
    public async Task<JsonElement> MovedAsync(string accessToken, Guid id, ApplicationStage to, string rationale = Rationale)
    {
        (ApplicationStage stage, uint version) = await StageAndVersionAsync(accessToken, id);
        ApiResult moved = await MoveAsync(accessToken, id, to.ToString(), version, rationale, to > stage ? FirstReason : null);
        moved.Status.ShouldBe(HttpStatusCode.OK, moved.Body);
        return moved.Json;
    }

    public async Task<JsonElement> ArchivedAsync(string accessToken, Guid id, ArchiveReason reason = ArchiveReason.DoesNotMeetCriteria, string rationale = Rationale)
    {
        ApiResult archived = await ArchiveAsync(accessToken, id, reason.ToString(), await VersionAsync(accessToken, id), rationale);
        archived.Status.ShouldBe(HttpStatusCode.OK, archived.Body);
        return archived.Json;
    }

    /// <summary>An Open position naming Hilal as its Hiring Manager, by Sena.</summary>
    public Task<Guid> OpenPositionAsync(string hrToken, Guid? hiringManagerId = null) =>
        install.Positions.InStatusAsync(hrToken, PositionStatus.Open, hiringManagerId ?? install.Hilal.Id);

    /// <summary>A candidate recorded and added to <paramref name="positionId"/> through the API; answers the application's id.</summary>
    public async Task<Guid> ApplicationAsync(string hrToken, Guid positionId, string fullName = "Ayşe Yılmaz", string? email = "ayse@example.test", string? phone = null, string? retentionEndsOn = "next-year")
    {
        Guid candidate = await Candidates.RecordedAsync(hrToken, fullName: fullName, email: email, phone: phone, retentionEndsOn: retentionEndsOn);
        ApiResult added = await Candidates.AddApplicationAsync(hrToken, candidate, positionId);
        added.Status.ShouldBe(HttpStatusCode.OK, added.Body);
        return added.Json.GetProperty("applications").EnumerateArray().Single(a => a.GetProperty("positionId").GetGuid() == positionId).GetProperty("id").GetGuid();
    }

    public Task<List<AuditLogEntry>> EntriesAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.AuditLogEntries.IgnoreQueryFilters().AsNoTracking().OrderBy(e => e.Sequence).ToListAsync(TestContext.Current.CancellationToken));

    public Task<List<AuditRationale>> RationalesAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.AuditRationales.IgnoreQueryFilters().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));

    public Task<JobApplication> StoredAsync(Guid id) =>
        TestTenants.QueryAsync(install.Factory, c => c.Applications.IgnoreQueryFilters().AsNoTracking().SingleAsync(a => a.Id == id, TestContext.Current.CancellationToken));

    /// <summary>The stage and archive state as stored, to show that something changed nothing.</summary>
    public async Task<(ApplicationStage Stage, DateTimeOffset? StageChangedAt, DateTimeOffset? ArchivedAt, ArchiveReason? Reason)> StateAsync(Guid id)
    {
        JobApplication stored = await StoredAsync(id);
        return (stored.Stage, stored.StageChangedAt, stored.ArchivedAt, stored.ArchiveReason);
    }
}
