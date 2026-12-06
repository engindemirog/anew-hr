using AnewHr.Application.Features.CandidateSummaries;
using AnewHr.Application.Features.CandidateSummaries.Queries.GetCandidateSummary;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// The Candidate summary of an application (spec 0019): a read for HR and the position's Hiring Manager. Every rule is in
/// the Application pipeline (roles first, then the row rule), so a refused caller learns nothing from the body. The answer
/// holds a candidate's evidence and interview notes, so no browser or proxy stores it (<c>no-store</c>).
/// </summary>
[ApiController]
public sealed class CandidateSummariesController(ISender sender) : ControllerBase
{
    [HttpGet("api/v1/applications/{id:guid}/candidate-summary")]
    public async Task<ActionResult<CandidateSummaryView>> Get(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await sender.Send(new GetCandidateSummaryQuery(id), cancellationToken));
    }
}
