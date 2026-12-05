using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.CandidateCvs.Commands.RemoveCv;
using AnewHr.Application.Features.CandidateCvs.Commands.ReplaceCv;
using AnewHr.Application.Features.CandidateCvs.Commands.UploadCv;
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
    /// <summary>A body may carry the largest file and its multipart framing; beyond, the server stops reading.</summary>
    public const long MaxRequestBytes = CandidateCv.MaxSizeBytes + (64 * 1024);

    /// <summary>A file part one byte over the limit is still read, so it is refused by the same rule as an import (AC-2).</summary>
    private const long MaxFilePartBytes = CandidateCv.MaxSizeBytes + 1;

    [HttpGet]
    public async Task<ActionResult<CandidateCvView>> Get(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        return Ok(await sender.Send(new GetCvQuery(id), cancellationToken));
    }

    [HttpPost]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFilePartBytes, MemoryBufferThreshold = (int)MaxRequestBytes)]
    public async Task<ActionResult<CandidateCvView>> Upload(Guid id, CancellationToken cancellationToken)
    {
        NoStore();
        byte[] file = await ReadFileAsync(cancellationToken);
        return Ok(await sender.Send(new UploadCvCommand(id, file), cancellationToken));
    }

    [HttpPost("{cvId:guid}/replace")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFilePartBytes, MemoryBufferThreshold = (int)MaxRequestBytes)]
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
    /// The bytes of the part named <c>file</c>. A body that is not a form or has no such part is an empty file; a body
    /// over the limits is too large. The part's file name is never read (it often holds the person's name, S3).
    /// </summary>
    private async Task<byte[]> ReadFileAsync(CancellationToken cancellationToken)
    {
        if (!Request.HasFormContentType)
        {
            return [];
        }

        IFormFile? part;
        try
        {
            IFormCollection form = await Request.ReadFormAsync(cancellationToken);
            part = form.Files.GetFile("file");
        }
        catch (InvalidDataException)
        {
            // A multipart section over MultipartBodyLengthLimit (or a malformed body).
            throw new FileRefusedException(FileRefusedException.TooLarge);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            throw new FileRefusedException(FileRefusedException.TooLarge);
        }

        // At most one byte over the limit (MultipartBodyLengthLimit): the size rule itself is the extractor's, after access.
        if (part is null || part.Length == 0)
        {
            return [];
        }

        byte[] bytes = new byte[part.Length];
        await using Stream stream = part.OpenReadStream();
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
    }
}
