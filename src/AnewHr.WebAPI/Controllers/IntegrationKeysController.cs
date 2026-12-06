using AnewHr.Application.Features.IntegrationKeys;
using AnewHr.Application.Features.IntegrationKeys.Commands.CreateIntegrationKey;
using AnewHr.Application.Features.IntegrationKeys.Commands.RevokeIntegrationKey;
using AnewHr.Application.Features.IntegrationKeys.Queries.ListIntegrationKeys;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Spec 0023: the organization's integration keys, for Administrators only (decided in the Application pipeline). The
/// create answer holds the key text once; no answer of this controller is kept by a browser or proxy cache, errors
/// included (<c>Cache-Control: no-store</c>, AC-1). A key presented here is no sign-in: these are staff requests.
/// </summary>
[ApiController]
[Route("api/v1/integration-keys")]
[NoStore]
public sealed class IntegrationKeysController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IntegrationKeysView>> List(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListIntegrationKeysQuery(), cancellationToken));

    [HttpPost]
    public async Task<ActionResult<CreatedIntegrationKey>> Create(CreateRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new CreateIntegrationKeyCommand(request.Name ?? string.Empty, request.Permissions ?? [], request.ExpiresInDays ?? 0, request.Code ?? string.Empty), cancellationToken));

    [HttpPost("{id:guid}/revoke")]
    public async Task<ActionResult<RevokedIntegrationKey>> Revoke(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new RevokeIntegrationKeyCommand(id), cancellationToken));

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    // The code is a credential: MVC logs action arguments at Trace (Known traps, spec 0010).
    public sealed record CreateRequest(string? Name, string[]? Permissions, int? ExpiresInDays, string? Code)
    {
        public override string ToString() => $"{nameof(CreateRequest)} {{ ExpiresInDays = {ExpiresInDays}, Code = *** }}";
    }

    /// <summary>No answer of this controller is kept by a browser or proxy cache, errors included (AC-1).</summary>
    [AttributeUsage(AttributeTargets.Class)]
    private sealed class NoStoreAttribute : Attribute, IResourceFilter
    {
        public void OnResourceExecuting(ResourceExecutingContext context) =>
            context.HttpContext.Response.OnStarting(() =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });

        public void OnResourceExecuted(ResourceExecutedContext context)
        {
        }
    }
}
