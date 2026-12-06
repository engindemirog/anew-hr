using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using AnewHr.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace AnewHr.IntegrationTests.Support;

/// <summary>Spec 0022: the import endpoint as the web app calls it, files built from rows, and the import entries as stored.</summary>
public sealed class ImportApi(PositionInstall install)
{
    public const string Heading = "full_name,email,phone,source,consent_status,consent_date,retention_end";

    public CandidateApi Candidates { get; } = new(install.Auth, install);

    public static string Url(Guid positionId) => $"{PositionApi.Url}/{positionId}/candidate-imports";

    private string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>One valid row: consent Given yesterday, retention one year ahead.</summary>
    public string Row(string name, string? email, string? phone = null, string source = "Email") =>
        $"{name},{email},{phone},{source},Given,{Iso(Candidates.Today.AddDays(-1))},{Iso(Candidates.Today.AddYears(1))}";

    /// <summary>A file of <paramref name="count"/> valid rows named <c>{prefix} n</c> with e-mails <c>{prefix}n@example.test</c>.</summary>
    public byte[] File(int count, string prefix = "aday") =>
        FileOf([.. Enumerable.Range(1, count).Select(i => Row($"{prefix} {i}", $"{prefix}{i}@example.test"))]);

    public static byte[] FileOf(params string[] rows) => Encoding.UTF8.GetBytes(Heading + "\r\n" + string.Join("\r\n", rows));

    public static MultipartFormDataContent Form(byte[] file, bool? confirmed = true, string fileName = "applicants.csv", string partName = "file")
    {
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        var form = new MultipartFormDataContent { { part, partName, fileName } };
        if (confirmed is { } value)
        {
            form.Add(new StringContent(value ? "true" : "false"), "confirmed");
        }

        return form;
    }

    public Task<ApiResult> ImportAsync(string? token, Guid positionId, byte[] file, bool? confirmed = true, string fileName = "applicants.csv") =>
        SendAsync(token, positionId, Form(file, confirmed, fileName));

    public async Task<ApiResult> SendAsync(string? token, Guid positionId, HttpContent? content)
    {
        using HttpResponseMessage response = await install.Auth.SendRawAsync(HttpMethod.Post, Url(positionId), content, token);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return new ApiResult(response.StatusCode, body, null, response.Headers.CacheControl?.ToString());
    }

    /// <summary>Every import entry of every organization with its count, in the order written.</summary>
    public Task<List<(AuditLogEntry Entry, AuditImportDetail Detail)>> EntriesAsync() =>
        TestTenants.QueryAsync(install.Factory, async c =>
            (await (from e in c.AuditLogEntries.IgnoreQueryFilters().AsNoTracking()
                    join d in c.AuditImportDetails.IgnoreQueryFilters().AsNoTracking() on e.Id equals d.AuditEntryId
                    orderby e.Sequence
                    select new { e, d }).ToListAsync(TestContext.Current.CancellationToken))
            .Select(x => (x.e, x.d)).ToList());

    /// <summary>All audit entries of every organization: a refused import appends none.</summary>
    public Task<int> AllEntriesAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.AuditLogEntries.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));

    /// <summary>Candidates, applications and both kinds of record, of every organization: a refused import adds to none.</summary>
    public async Task<(int Candidates, int Applications, int CandidateRecords, int ApplicationRecords)> CountsAsync() =>
        (await Candidates.CandidateCountAsync(), (await Candidates.ApplicationsAsync()).Count, (await Candidates.CandidateRecordsAsync()).Count, (await Candidates.ApplicationRecordsAsync()).Count);
}
