using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.CandidateCvs.Commands.RemoveCv;
using AnewHr.Application.Features.CandidateCvs.Commands.ReplaceCv;
using AnewHr.Application.Features.CandidateCvs.Commands.UploadCv;
using AnewHr.Application.Features.CandidateCvs.Queries.CheckCvUploadAccess;
using AnewHr.Application.Features.CandidateCvs.Queries.GetCv;
using AnewHr.Application.Features.CandidateCvs.Queries.GetCvEvidenceText;
using AnewHr.Application.Features.CandidateCvs.Queries.GetCvOriginal;
using AnewHr.Domain.Recruiting;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// A candidate's CV (spec 0015): HR Specialists and HR Managers only, decided in the Application pipeline before any
/// lookup. Uploads are multipart with one part named <c>file</c>, read inside the action (never bound as an action
/// argument, so MVC's Trace log of arguments never sees the file or its name), held in memory only and bounded. Every
/// answer is <c>no-store</c>; the original goes as an attachment with its recognized type and content sniffing off.
/// </summary>
[ApiController]
[Route("api/v1/candidates/{id:guid}/cv")]
public sealed class CandidateCvsController(ISender sender) : ControllerBase
{
    /// <summary>A body may carry the largest file and its multipart framing; the rest of a longer body is read and discarded.</summary>
    public const long MaxRequestBytes = CandidateCv.MaxSizeBytes + (64 * 1024);

    /// <summary>
    /// The server reads a body up to this size (fix round 1, VERIFY F1), keeping at most <see cref="MaxRequestBytes"/> of it:
    /// a body over the limit is read to its end and discarded, so the client receives the too-large answer instead of a
    /// connection reset while it is still sending. Past this the server stops reading and closes the connection.
    /// </summary>
    public const long MaxDrainedBytes = 64L * 1024 * 1024;

    [HttpGet]
    public async Task<ActionResult<CandidateCvView>> Get(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new GetCvQuery(id), cancellationToken));
    }

    [HttpPost]
    [RequestSizeLimit(MaxDrainedBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, MemoryBufferThreshold = (int)MaxRequestBytes)]
    [NoFormBinding]
    public async Task<ActionResult<CandidateCvView>> Upload(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        byte[] file = await ReadFileAsync(cancellationToken);
        return Ok(await sender.Send(new UploadCvCommand(id, file), cancellationToken));
    }

    [HttpPost("{cvId:guid}/replace")]
    [RequestSizeLimit(MaxDrainedBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes, MemoryBufferThreshold = (int)MaxRequestBytes)]
    [NoFormBinding]
    public async Task<ActionResult<CandidateCvView>> Replace(Guid id, Guid cvId, CancellationToken cancellationToken)
    {
        NoStore();
        byte[] file = await ReadFileAsync(cancellationToken);
        return Ok(await sender.Send(new ReplaceCvCommand(id, cvId, file), cancellationToken));
    }

    [HttpDelete("{cvId:guid}")]
    public async Task<ActionResult<CandidateCvView>> Remove(Guid id, Guid cvId, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new RemoveCvCommand(id, cvId), cancellationToken));
    }

    /// <summary>The original exactly as uploaded, saved by the browser, never rendered: <c>A-NNNN-cv.pdf</c> or <c>.docx</c>.</summary>
    [HttpGet("{cvId:guid}/original")]
    public async Task<IActionResult> Original(Guid id, Guid cvId, CancellationToken cancellationToken)
    {
        NoStore();
        CvOriginal original = await sender.Send(new GetCvOriginalQuery(id, cvId), cancellationToken);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(original.Content, original.ContentType, original.FileName);
    }

    [HttpGet("{cvId:guid}/evidence-text")]
    public async Task<ActionResult<CvEvidenceTextView>> EvidenceText(Guid id, Guid cvId, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new GetCvEvidenceTextQuery(id, cvId), cancellationToken));
    }

    private void NoStore()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
    }

    /// <summary>
    /// The bytes of the part named <c>file</c>, read only after the caller's access is checked (review L-3). A body over the
    /// request limit — declared by its length, or found while streaming at the server's limit — is too large (VERIFY F1);
    /// a body that is not a form or has no such part is an empty file; a malformed form is damaged (review L-4). A file
    /// part over 5 MB within the request limit is read and refused by the extractor's own rule, as an import would be
    /// (AC-2). The part's file name is never read (it often holds the person's name, S3).
    /// </summary>
    private async Task<byte[]> ReadFileAsync(CancellationToken cancellationToken)
    {
        await sender.Send(new CheckCvUploadAccessQuery(), cancellationToken);
        if (Request.ContentLength > MaxRequestBytes)
        {
            await DiscardBodyAsync(cancellationToken);
            throw new FileRefusedException(FileRefusedException.TooLarge);
        }

        if (!Request.HasFormContentType)
        {
            return [];
        }

        // At most MaxRequestBytes are kept: a longer body (sent in chunks, without a declared length) is too large.
        var body = new MemoryStream();
        if (!await CopyAtMostAsync(Request.Body, body, MaxRequestBytes, cancellationToken))
        {
            await DiscardBodyAsync(cancellationToken);
            throw new FileRefusedException(FileRefusedException.TooLarge);
        }

        body.Position = 0;
        Request.Body = body;
        IFormFile? part;
        try
        {
            IFormCollection form = await Request.ReadFormAsync(cancellationToken);
            part = form.Files.GetFile("file");
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException && !cancellationToken.IsCancellationRequested)
        {
            // Multipart framing that does not parse: a missing or broken boundary, a body that ends inside a part (review L-4).
            throw new FileRefusedException(FileRefusedException.Damaged);
        }

        if (part is null || part.Length == 0)
        {
            return [];
        }

        byte[] bytes = new byte[part.Length];
        await using Stream stream = part.OpenReadStream();
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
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
