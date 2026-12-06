using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.IntegrationTests.Support;

/// <summary>One answer of the CV endpoints with its headers (spec 0015).</summary>
public sealed record CvResult(HttpStatusCode Status, byte[] Body, string? ContentType, string? FileName, string? CacheControl, string? Pragma, string? NoSniff)
{
    public string Text => System.Text.Encoding.UTF8.GetString(Body);

    public JsonElement Json => JsonDocument.Parse(Body).RootElement;

    public string? Code => Body.Length > 0 && ContentType?.Contains("json", StringComparison.Ordinal) == true && Json.TryGetProperty("code", out JsonElement code) ? code.GetString() : null;

    public Guid? CvId => Json.GetProperty("cvId") is { ValueKind: JsonValueKind.String } id ? id.GetGuid() : null;
}

/// <summary>Calls a candidate's CV endpoints (spec 0015) as the web app does: a multipart form with one part named <c>file</c>.</summary>
public sealed class CvApi(PositionInstall install)
{
    public CandidateApi Candidates { get; } = new(install.Auth, install);

    public static string Url(Guid candidateId) => $"{CandidateApi.Url}/{candidateId}/cv";

    public Task<CvResult> GetAsync(string? token, Guid candidateId) => SendAsync(HttpMethod.Get, Url(candidateId), null, token);

    /// <param name="fileName">The name the browser sends with the part; the server never reads it.</param>
    public Task<CvResult> UploadAsync(string? token, Guid candidateId, byte[] file, string fileName = "cv.pdf") =>
        SendAsync(HttpMethod.Post, Url(candidateId), Form(file, fileName), token);

    public Task<CvResult> ReplaceAsync(string? token, Guid candidateId, Guid cvId, byte[] file, string fileName = "cv.pdf") =>
        SendAsync(HttpMethod.Post, $"{Url(candidateId)}/{cvId}/replace", Form(file, fileName), token);

    public Task<CvResult> RemoveAsync(string? token, Guid candidateId, Guid cvId) => SendAsync(HttpMethod.Delete, $"{Url(candidateId)}/{cvId}", null, token);

    public Task<CvResult> OriginalAsync(string? token, Guid candidateId, Guid cvId) => SendAsync(HttpMethod.Get, $"{Url(candidateId)}/{cvId}/original", null, token);

    public Task<CvResult> EvidenceTextAsync(string? token, Guid candidateId, Guid cvId) => SendAsync(HttpMethod.Get, $"{Url(candidateId)}/{cvId}/evidence-text", null, token);

    public Task<CvResult> SendAsync(HttpMethod method, string path, HttpContent? content, string? token) => SendCoreAsync(method, path, content, token);

    /// <summary>Uploads and answers the new CV's id; fails the test if the upload is refused.</summary>
    public async Task<Guid> UploadedAsync(string token, Guid candidateId, byte[] file)
    {
        CvResult uploaded = await UploadAsync(token, candidateId, file);
        return uploaded.Status == HttpStatusCode.OK ? uploaded.CvId!.Value : throw new InvalidOperationException($"Upload refused: {uploaded.Status} {uploaded.Text}");
    }

    public static MultipartFormDataContent Form(byte[] file, string fileName)
    {
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { part, "file", fileName } };
    }

    public Task<List<CandidateCv>> StoredAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.CandidateCvs.IgnoreQueryFilters().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));

    public Task<List<CandidateCvRecord>> RecordsAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.CandidateCvRecords.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.Sequence).ToListAsync(TestContext.Current.CancellationToken));

    private async Task<CvResult> SendCoreAsync(HttpMethod method, string path, HttpContent? content, string? token)
    {
        using HttpResponseMessage response = await install.Auth.SendRawAsync(method, path, content, token);
        byte[] body = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        return new CvResult(
            response.StatusCode,
            body,
            response.Content.Headers.ContentType?.ToString(),
            response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName,
            response.Headers.CacheControl?.ToString(),
            response.Headers.Pragma.ToString(),
            response.Headers.TryGetValues("X-Content-Type-Options", out IEnumerable<string>? values) ? string.Join(',', values) : null);
    }
}
