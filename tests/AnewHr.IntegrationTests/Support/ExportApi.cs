using System.Net;
using System.Net.Http.Json;
using System.Text;
using AnewHr.Domain.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace AnewHr.IntegrationTests.Support;

/// <summary>The answer of an export as the browser receives it: status, raw bytes and the headers the spec names.</summary>
public sealed record ExportResult(
    HttpStatusCode Status,
    byte[] Body,
    string? ContentType,
    string? FileName,
    string? Disposition,
    string? CacheControl,
    string? NoSniff,
    int? Rows,
    int? LeftOut)
{
    /// <summary>The body after the byte-order mark, as text.</summary>
    public string Text => new UTF8Encoding(false).GetString(Body, 3, Body.Length - 3);

    /// <summary>The body as a standard CSV reader reads it with the given separator (<see cref="TextFieldParser"/>).</summary>
    public List<string[]> ReadBack(char separator)
    {
        using var parser = new TextFieldParser(new MemoryStream(Body), Encoding.UTF8, detectEncoding: true)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false,
        };
        parser.SetDelimiters(separator.ToString());
        List<string[]> rows = [];
        while (!parser.EndOfData)
        {
            rows.Add(parser.ReadFields()!);
        }

        return rows;
    }

    /// <summary>The problem code of a refusal.</summary>
    public string? Code => Body.Length > 0 && ContentType?.StartsWith("application/problem+json", StringComparison.Ordinal) == true
        ? System.Text.Json.JsonDocument.Parse(Body).RootElement.GetProperty("code").GetString()
        : null;
}

/// <summary>Spec 0021: the export endpoint as the web app calls it, and the export entries as stored.</summary>
public sealed class ExportApi(PositionInstall install)
{
    public static string Url(Guid positionId) => $"{PositionApi.Url}/{positionId}/pipeline/export";

    public async Task<ExportResult> ExportAsync(string? token, Guid positionId, string? separator = "Comma")
    {
        using HttpResponseMessage response = await install.Auth.SendRawAsync(HttpMethod.Post, Url(positionId), JsonContent.Create(new { separator }), token);
        byte[] body = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        static int? Count(HttpResponseMessage response, string name) =>
            response.Headers.TryGetValues(name, out IEnumerable<string>? values) ? int.Parse(values.Single(), System.Globalization.CultureInfo.InvariantCulture) : null;
        return new ExportResult(
            response.StatusCode,
            body,
            response.Content.Headers.ContentType?.ToString(),
            response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName,
            response.Content.Headers.ContentDisposition?.DispositionType,
            response.Headers.CacheControl?.ToString(),
            response.Headers.TryGetValues("X-Content-Type-Options", out IEnumerable<string>? sniff) ? string.Join(',', sniff) : null,
            Count(response, "X-Export-Rows"),
            Count(response, "X-Export-Left-Out"));
    }

    /// <summary>Every export entry of every organization with its counts, in the order written.</summary>
    public Task<List<(AuditLogEntry Entry, AuditExportDetail Detail)>> EntriesAsync() =>
        TestTenants.QueryAsync(install.Factory, async c =>
            (await (from e in c.AuditLogEntries.IgnoreQueryFilters().AsNoTracking()
                    join d in c.AuditExportDetails.IgnoreQueryFilters().AsNoTracking() on e.Id equals d.AuditEntryId
                    orderby e.Sequence
                    select new { e, d }).ToListAsync(TestContext.Current.CancellationToken))
            .Select(x => (x.e, x.d)).ToList());

    /// <summary>All audit entries of every organization: a refused export appends none at all.</summary>
    public Task<int> AllEntriesAsync() =>
        TestTenants.QueryAsync(install.Factory, c => c.AuditLogEntries.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));
}
