using System.Globalization;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.ExportPositionApplications;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplications;
using AnewHr.Application.Features.Pipeline.Queries.GetPositionPipeline;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// A position's pipeline, masked for every role (spec 0011, Requirement 6). Its own controller, so the positions
/// and position-applications controllers are not touched; the row rule of spec 0008 applies in the Application pipeline.
/// </summary>
[ApiController]
[Route("api/v1/positions/{id:guid}/pipeline")]
public sealed class PipelineController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PositionPipelineView>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetPositionPipelineQuery(id), cancellationToken));

    /// <summary>
    /// Spec 0020: HR moves 1 to 50 applications of one stage one step forward at once, all or none. A refused batch
    /// answers 409 <c>applications.bulk-refused</c> with every refused application (business id only when found).
    /// </summary>
    [HttpPost("moves")]
    public async Task<ActionResult<BulkMoveView>> MoveSeveral(Guid id, BulkMoveRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(
            new MoveApplicationsCommand(id, request.FromStage ?? string.Empty, request.Items?.Select(i => new BulkMoveItem(i.ApplicationId ?? Guid.Empty, i.Version ?? 0)).ToList(), request.Reason ?? string.Empty, request.Note),
            cancellationToken));

    /// <summary>
    /// Spec 0021: HR downloads the position's applications as a CSV file (plan 0021, A-5: under the pipeline's route). A
    /// POST, never a GET: it appends an audit log entry, so no link, prefetch or reload may trigger it. The entry is
    /// saved before this answer is written; the file goes as an attachment, never cached and never sniffed, with the
    /// counts the screen tells the person in <c>X-Export-Rows</c> and <c>X-Export-Left-Out</c>.
    /// </summary>
    [HttpPost("export")]
    public async Task<IActionResult> Export(Guid id, ExportRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        ExportedFile file = await sender.Send(new ExportPositionApplicationsCommand(id, request.Separator ?? string.Empty), cancellationToken);
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers[RowsHeader] = file.RowsWritten.ToString(CultureInfo.InvariantCulture);
        Response.Headers[LeftOutHeader] = file.RowsLeftOut.ToString(CultureInfo.InvariantCulture);
        return File(file.Content, "text/csv; charset=utf-8", file.FileName);
    }

    public const string RowsHeader = "X-Export-Rows";

    public const string LeftOutHeader = "X-Export-Left-Out";

    // Optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    public sealed record ExportRequest(string? Separator);

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    // The note is user content: MVC logs action arguments at Trace, so the text form leaves it out (spec 0011, AC-8).
    public sealed record BulkMoveRequest(string? FromStage, IReadOnlyList<BulkMoveRequestItem>? Items, string? Reason, string? Note)
    {
        public override string ToString() => $"{nameof(BulkMoveRequest)} {{ FromStage = {FromStage}, Items = {Items?.Count}, Reason = {Reason} }}";
    }

    public sealed record BulkMoveRequestItem(Guid? ApplicationId, uint? Version);
}
