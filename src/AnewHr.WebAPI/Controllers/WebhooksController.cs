using AnewHr.Application.Features.Webhooks;
using AnewHr.Application.Features.Webhooks.Commands.DeleteWebhookEndpoint;
using AnewHr.Application.Features.Webhooks.Commands.DisableWebhookEndpoint;
using AnewHr.Application.Features.Webhooks.Commands.EnableWebhookEndpoint;
using AnewHr.Application.Features.Webhooks.Commands.RegisterWebhookEndpoint;
using AnewHr.Application.Features.Webhooks.Queries.ListWebhookDeliveries;
using AnewHr.Application.Features.Webhooks.Queries.ListWebhookEndpoints;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Spec 0024: the organization's webhook endpoints and their delivery logs, for Administrators only (decided in the
/// Application pipeline). The register answer holds the signing secret once; no answer of this controller is kept by a
/// browser or proxy cache, errors included (<c>Cache-Control: no-store</c>, AC-1).
/// </summary>
[ApiController]
[Route("api/v1/webhooks")]
[NoStore]
public sealed class WebhooksController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<WebhookEndpointsView>> List(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListWebhookEndpointsQuery(), cancellationToken));

    [HttpPost]
    public async Task<ActionResult<RegisteredWebhookEndpoint>> Register(RegisterRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new RegisterWebhookEndpointCommand(request.Name ?? string.Empty, request.Url ?? string.Empty, request.Events ?? [], request.Code ?? string.Empty), cancellationToken));

    [HttpPost("{id:guid}/disable")]
    public async Task<ActionResult<WebhookEndpointChanged>> Disable(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new DisableWebhookEndpointCommand(id), cancellationToken));

    [HttpPost("{id:guid}/enable")]
    public async Task<ActionResult<WebhookEndpointChanged>> Enable(Guid id, EnableRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new EnableWebhookEndpointCommand(id, request.Code ?? string.Empty), cancellationToken));

    [HttpPost("{id:guid}/delete")]
    public async Task<ActionResult<WebhookEndpointChanged>> Delete(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new DeleteWebhookEndpointCommand(id), cancellationToken));

    [HttpGet("{id:guid}/deliveries")]
    public async Task<ActionResult<WebhookDeliveriesView>> Deliveries(Guid id, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListWebhookDeliveriesQuery(id), cancellationToken));

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    // The code is a credential and the address may carry one in its query string: MVC logs action arguments at Trace
    // (Known traps, spec 0010), so neither is printed.
    public sealed record RegisterRequest(string? Name, string? Url, string[]? Events, string? Code)
    {
        public override string ToString() => $"{nameof(RegisterRequest)} {{ Events = {Events?.Length ?? 0}, Url = ***, Code = *** }}";
    }

    public sealed record EnableRequest(string? Code)
    {
        public override string ToString() => $"{nameof(EnableRequest)} {{ Code = *** }}";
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
