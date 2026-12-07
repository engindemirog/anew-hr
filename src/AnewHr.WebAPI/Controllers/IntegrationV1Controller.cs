using AnewHr.Application.Features.IntegrationApi;
using AnewHr.Application.Features.IntegrationApi.Queries.ListApplications;
using AnewHr.Application.Features.IntegrationApi.Queries.ListPositions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Spec 0023: the integration API, version 1 — read only. Every call is decided in the Application pipeline from the
/// presented key alone (<c>Authorization: Bearer &lt;key&gt;</c>); no staff sign-in is read on these addresses, and the
/// organization is the key's. Inputs are read as text (the page size included), so nothing is answered before the key
/// check. Every answer, errors included, is <c>Cache-Control: no-store</c> and <c>X-Content-Type-Options: nosniff</c>.
/// The reference for integrators is <c>docs/integration-api.md</c>.
/// </summary>
[ApiController]
[Route("api/integration/v1")]
[IntegrationHeaders]
public sealed class IntegrationV1Controller(ISender sender) : ControllerBase
{
    [HttpGet("positions")]
    public async Task<ActionResult<IntegrationPage<IntegrationPositionView>>> Positions([FromQuery] string? pageSize, [FromQuery] string? after, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListIntegrationPositionsQuery(pageSize, after), cancellationToken));

    [HttpGet("positions/{businessId}/applications")]
    public async Task<ActionResult<IntegrationPage<IntegrationApplicationView>>> Applications(string businessId, [FromQuery] string? pageSize, [FromQuery] string? after, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListIntegrationApplicationsQuery(businessId, pageSize, after), cancellationToken));

    /// <summary>No answer is kept by a cache or sniffed as another type, errors included (AC-4).</summary>
    [AttributeUsage(AttributeTargets.Class)]
    private sealed class IntegrationHeadersAttribute : Attribute, IResourceFilter
    {
        public void OnResourceExecuting(ResourceExecutingContext context) =>
            context.HttpContext.Response.OnStarting(() =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                context.HttpContext.Response.Headers.XContentTypeOptions = "nosniff";
                return Task.CompletedTask;
            });

        public void OnResourceExecuted(ResourceExecutedContext context)
        {
        }
    }
}
