using System.Globalization;
using System.Net;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AnewHr.IntegrationTests.Support;

/// <summary>Calls the candidates API and a position's applications (spec 0010) as the web app does.</summary>
public sealed class CandidateApi(AuthApi api, PositionInstall install)
{
    public const string Url = "/api/v1/candidates";

    /// <summary>The installation's "today" (UTC), from its fixed clock.</summary>
    public DateOnly Today => DateOnly.FromDateTime(install.Clock.GetUtcNow().UtcDateTime);

    public static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public Task<ApiResult> ListAsync(string? accessToken) => api.SendAsync(HttpMethod.Get, Url, accessToken: accessToken);

    public Task<ApiResult> GetAsync(string? accessToken, Guid id) => api.SendAsync(HttpMethod.Get, $"{Url}/{id}", accessToken: accessToken);

    /// <summary>Records a candidate; by default with an e-mail, consent Given today, retention one year ahead.</summary>
    public Task<ApiResult> RecordAsync(
        string? accessToken,
        string? fullName = "Ayşe Yılmaz",
        string? email = "ayse@example.test",
        string? phone = null,
        string? source = "Email",
        string? consentStatus = "Given",
        string? consentDate = "today",
        string? retentionEndsOn = "next-year") =>
        api.SendAsync(
            HttpMethod.Post,
            Url,
            new
            {
                fullName,
                email,
                phone,
                source,
                consentStatus,
                consentDate = consentDate == "today" ? (consentStatus == "Given" ? Iso(Today) : null) : consentDate,
                retentionEndsOn = retentionEndsOn == "next-year" ? Iso(Today.AddYears(1)) : retentionEndsOn,
            },
            accessToken);

    public Task<ApiResult> ConsentAsync(string? accessToken, Guid id, string status, string? date, uint version) =>
        api.SendAsync(HttpMethod.Post, $"{Url}/{id}/consent", new { status, date, version }, accessToken);

    public Task<ApiResult> AddApplicationAsync(string? accessToken, Guid id, Guid positionId) =>
        api.SendAsync(HttpMethod.Post, $"{Url}/{id}/applications", new { positionId }, accessToken);

    public Task<ApiResult> PositionApplicationsAsync(string? accessToken, Guid positionId) =>
        api.SendAsync(HttpMethod.Get, $"{PositionApi.Url}/{positionId}/applications", accessToken: accessToken);

    /// <summary>Records a candidate and answers its id; fails the test if recording is refused.</summary>
    public async Task<Guid> RecordedAsync(string accessToken, string fullName = "Ayşe Yılmaz", string? email = "ayse@example.test", string? phone = null, string consentStatus = "Given", string? retentionEndsOn = "next-year")
    {
        ApiResult recorded = await RecordAsync(accessToken, fullName: fullName, email: email, phone: phone, consentStatus: consentStatus, retentionEndsOn: retentionEndsOn);
        recorded.Status.ShouldBe(HttpStatusCode.Created, recorded.Body);
        return recorded.Json.GetProperty("id").GetGuid();
    }

    public async Task<uint> VersionAsync(string accessToken, Guid id)
    {
        ApiResult details = await GetAsync(accessToken, id);
        details.Status.ShouldBe(HttpStatusCode.OK, details.Body);
        return details.Json.GetProperty("version").GetUInt32();
    }

    public Task<int> CandidateCountAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.Candidates.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));

    public Task<Candidate> StoredAsync(Guid id) =>
        TestTenants.QueryAsync(install.Factory, c => c.Candidates.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == id, TestContext.Current.CancellationToken));

    /// <summary>Spec 0015: the one stored candidate of that name.</summary>
    public Task<Candidate> StoredByNameAsync(string fullName) =>
        TestTenants.QueryAsync(install.Factory, c => c.Candidates.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.FullName == fullName, TestContext.Current.CancellationToken));

    public Task<List<JobApplication>> ApplicationsAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.Applications.IgnoreQueryFilters().AsNoTracking().OrderBy(a => a.AppliedAt).ToListAsync(TestContext.Current.CancellationToken));

    public Task<List<CandidateChangeRecord>> CandidateRecordsAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.CandidateChangeRecords.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.At).ThenBy(r => r.Id).ToListAsync(TestContext.Current.CancellationToken));

    public Task<List<ApplicationChangeRecord>> ApplicationRecordsAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.ApplicationChangeRecords.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.At).ThenBy(r => r.Id).ToListAsync(TestContext.Current.CancellationToken));
}
