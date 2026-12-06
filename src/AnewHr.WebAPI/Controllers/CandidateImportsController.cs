using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Candidates.Commands.ImportCandidates;
using AnewHr.Application.Features.Candidates.Import;
using AnewHr.Application.Features.Candidates.Queries.CheckImportAccess;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Imports a position's applicants from a CSV file (spec 0022): HR Specialists and HR Managers only, decided in the
/// Application pipeline before the body is read (plan 0022, A-10). The body is multipart with a part named <c>file</c>
/// and a field <c>confirmed</c>; it is read inside the action, after the access check (never bound as an action
/// argument, so MVC's Trace log of arguments never sees the file), held in memory only and bounded. The part's file name
/// and declared type are never read: the content decides. Every answer is <c>no-store</c>.
/// </summary>
[ApiController]
[Route("api/v1/positions/{id:guid}/candidate-imports")]
public sealed class CandidateImportsController(ISender sender) : ControllerBase
{
    /// <summary>A body may carry the largest file and its multipart framing; the rest of a longer body is read and discarded.</summary>
    public const long MaxRequestBytes = CandidateCsvReader.MaxBytes + (64 * 1024);

    /// <summary>The server reads a body up to this size, keeping at most <see cref="MaxRequestBytes"/> (spec 0015's pattern).</summary>
    public const long MaxDrainedBytes = 64L * 1024 * 1024;

    [HttpPost]
    [RequestSizeLimit(MaxDrainedBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, MemoryBufferThreshold = (int)MaxRequestBytes)]
    [NoFormBinding]
    public async Task<ActionResult<ImportResult>> Import(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        await sender.Send(new CheckCandidateImportAccessQuery(), cancellationToken);
        (byte[] file, bool confirmed) = await ReadFormAsync(cancellationToken);
        ImportResult result = await sender.Send(new ImportCandidatesCommand(id, confirmed, file), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>
    /// The bytes of the part named <c>file</c> and the <c>confirmed</c> field, read only after the caller's access is
    /// checked. A body over the limit — declared by its length, or found while streaming — is too large; a body that is
    /// not a form or has no such part is an empty file; a malformed form is unreadable (its own code: it has no row).
    /// </summary>
    private async Task<(byte[] File, bool Confirmed)> ReadFormAsync(CancellationToken cancellationToken)
    {
        if (Request.ContentLength > MaxRequestBytes)
        {
            await DiscardBodyAsync(cancellationToken);
            throw ImportRefusedException.File(CsvFileRefusal.TooLarge);
        }

        if (!Request.HasFormContentType)
        {
            return ([], false);
        }

        var body = new MemoryStream();
        if (!await CopyAtMostAsync(Request.Body, body, MaxRequestBytes, cancellationToken))
        {
            await DiscardBodyAsync(cancellationToken);
            throw ImportRefusedException.File(CsvFileRefusal.TooLarge);
        }

        body.Position = 0;
        Request.Body = body;
        IFormCollection form;
        try
        {
            form = await Request.ReadFormAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException && !cancellationToken.IsCancellationRequested)
        {
            throw ImportRefusedException.File(ImportRefusedException.FormUnreadable);
        }

        bool confirmed = string.Equals(form["confirmed"].ToString(), "true", StringComparison.OrdinalIgnoreCase);
        IFormFile? part = form.Files.GetFile("file");
        if (part is null || part.Length == 0)
        {
            return ([], confirmed);
        }

        byte[] bytes = new byte[part.Length];
        await using Stream stream = part.OpenReadStream();
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        return (bytes, confirmed);
    }

    /// <summary>Copies at most <paramref name="limit"/> bytes; answers false when the source holds more.</summary>
    private static async Task<bool> CopyAtMostAsync(Stream source, Stream target, long limit, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = await ReadBodyAsync(source, buffer, cancellationToken)) > 0)
        {
            copied += read;
            if (copied > limit)
            {
                return false;
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return true;
    }

    /// <summary>Reads the rest of the body into nothing, up to the server's limit (<see cref="MaxDrainedBytes"/>).</summary>
    private async Task DiscardBodyAsync(CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[81920];
        while (await ReadBodyAsync(Request.Body, buffer, cancellationToken) > 0)
        {
        }
    }

    /// <summary>One read of the body; the server's request size limit ends it (the connection is then closed by the server).</summary>
    private static async Task<int> ReadBodyAsync(Stream body, byte[] buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await body.ReadAsync(buffer, cancellationToken);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return 0;
        }
    }
}
