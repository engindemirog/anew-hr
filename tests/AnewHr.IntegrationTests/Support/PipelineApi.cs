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

    public Task<ApiResult> MoveAsync(string? accessToken, Guid id, string? toStage, uint? version, string? rationale = Rationale) =>
        install.Auth.SendAsync(HttpMethod.Post, $"{Url}/{id}/moves", new { toStage, rationale, version }, accessToken);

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

    /// <summary>Moves through the API with the current version; fails the test if refused.</summary>
    public async Task<JsonElement> MovedAsync(string accessToken, Guid id, ApplicationStage to, string rationale = Rationale)
    {
        ApiResult moved = await MoveAsync(accessToken, id, to.ToString(), await VersionAsync(accessToken, id), rationale);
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
