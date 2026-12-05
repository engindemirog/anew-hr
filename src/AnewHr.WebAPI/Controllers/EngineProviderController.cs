using AnewHr.Application.Features.EngineProviders.Commands.ChangeEngineModel;
using AnewHr.Application.Features.EngineProviders.Commands.RemoveEngineProvider;
using AnewHr.Application.Features.EngineProviders.Commands.ReplaceEngineKey;
using AnewHr.Application.Features.EngineProviders.Commands.SaveEngineProvider;
using AnewHr.Application.Features.EngineProviders.Commands.TestEngineConnection;
using AnewHr.Application.Features.EngineProviders.Queries.GetEngineProvider;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Spec 0013: the organization's engine provider set-up, for Administrators only (decided in the Application
/// pipeline). No answer carries the key, only its last four characters, and none is stored by a cache
/// (<c>Cache-Control: no-store</c>, also on errors).
/// </summary>
[ApiController]
[Route("api/v1/engine-provider")]
[NoStore]
public sealed class EngineProviderController(ISender sender) : ControllerBase
{
    /// <summary>An absent version is no version a set-up has: the change is "changed meanwhile".</summary>
    private const uint NoVersion = 0;

    [HttpGet]
    public async Task<ActionResult<EngineProviderView>> Get(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetEngineProviderQuery(), cancellationToken));

    [HttpPut]
    public async Task<ActionResult<EngineProviderView>> Save(SaveRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new SaveEngineProviderCommand(request.Provider ?? string.Empty, request.Model ?? string.Empty, request.ApiKey ?? string.Empty), cancellationToken));

    [HttpPost("model")]
    public async Task<ActionResult<EngineProviderView>> ChangeModel(ChangeModelRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ChangeEngineModelCommand(request.Model ?? string.Empty, request.Version ?? NoVersion), cancellationToken));

    [HttpPost("key")]
    public async Task<ActionResult<EngineProviderView>> ReplaceKey(ReplaceKeyRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ReplaceEngineKeyCommand(request.ApiKey ?? string.Empty, request.Version ?? NoVersion), cancellationToken));

    [HttpDelete]
    public async Task<ActionResult<EngineProviderView>> Remove([FromQuery] uint? version, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new RemoveEngineProviderCommand(version ?? NoVersion), cancellationToken));

    [HttpPost("test")]
    public async Task<ActionResult<TestEngineConnectionResponse>> Test(VersionRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new TestEngineConnectionCommand(request.Version ?? NoVersion), cancellationToken));

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    // Requests holding the key print none of it: MVC logs action arguments at Trace (Known traps, spec 0010).
    public sealed record SaveRequest(string? Provider, string? Model, string? ApiKey)
    {
        public override string ToString() => $"{nameof(SaveRequest)} {{ Provider = {Provider}, Model = {Model}, ApiKey = *** }}";
    }

    public sealed record ChangeModelRequest(string? Model, uint? Version);

    public sealed record ReplaceKeyRequest(string? ApiKey, uint? Version)
    {
        public override string ToString() => $"{nameof(ReplaceKeyRequest)} {{ ApiKey = ***, Version = {Version} }}";
    }

    public sealed record VersionRequest(uint? Version);

    /// <summary>No answer of this controller is kept by a browser or proxy cache, errors included (S7).</summary>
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
