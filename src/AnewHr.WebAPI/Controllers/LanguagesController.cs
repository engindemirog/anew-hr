using AnewHr.Application.Features.Localization.Commands.AddLanguage;
using AnewHr.Application.Features.Localization.Commands.MakeDefault;
using AnewHr.Application.Features.Localization.Commands.RemoveLanguage;
using AnewHr.Application.Features.Localization.Commands.SetTranslation;
using AnewHr.Application.Features.Localization.Queries.GetLanguageOverview;
using AnewHr.Application.Features.Localization.Queries.GetTexts;
using AnewHr.Application.Features.Localization.Queries.GetTranslations;
using AnewHr.Application.Features.Localization.Queries.ListLanguages;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using NArchitecture.Core.Mediator;

namespace AnewHr.WebAPI.Controllers;

/// <summary>
/// Spec 0006: the languages every switch offers and the texts of added languages (anonymous: Setup and
/// Sign in need them), and language management for Administrators.
/// </summary>
[ApiController]
[Route("api/v1/languages")]
public sealed class LanguagesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ListLanguagesResponse>> List(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new ListLanguagesQuery(), cancellationToken));

    /// <summary>
    /// Key → text of an added language. The ETag is the language's version: an unchanged language answers
    /// 304, and <c>no-cache</c> makes the browser ask each time, so a saved translation shows on the next
    /// screen (AC-3).
    /// </summary>
    [HttpGet("{tag}/texts")]
    public async Task<IActionResult> Texts(string tag, CancellationToken cancellationToken)
    {
        GetTextsResponse texts = await sender.Send(new GetTextsQuery(tag), cancellationToken);
        var etag = new EntityTagHeaderValue($"\"{texts.Version}\"");
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.ETag = etag.ToString();
        if (Request.GetTypedHeaders().IfNoneMatch.Any(m => m.Compare(etag, useStrongComparison: false)))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return Ok(texts.Texts);
    }

    [HttpGet("overview")]
    public async Task<ActionResult<GetLanguageOverviewResponse>> Overview(CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetLanguageOverviewQuery(), cancellationToken));

    [HttpPost]
    public async Task<ActionResult<AddLanguageResponse>> Add(AddLanguageRequest request, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new AddLanguageCommand(request.Tag ?? string.Empty, request.Name ?? string.Empty), cancellationToken));

    [HttpPost("{tag}/default")]
    public async Task<IActionResult> MakeDefault(string tag, CancellationToken cancellationToken)
    {
        await sender.Send(new MakeDefaultCommand(tag), cancellationToken);
        return NoContent();
    }

    [HttpDelete("{tag}")]
    public async Task<IActionResult> Remove(string tag, CancellationToken cancellationToken)
    {
        await sender.Send(new RemoveLanguageCommand(tag), cancellationToken);
        return NoContent();
    }

    [HttpGet("{tag}/translations")]
    public async Task<ActionResult<GetTranslationsResponse>> Translations(string tag, CancellationToken cancellationToken) =>
        Ok(await sender.Send(new GetTranslationsQuery(tag), cancellationToken));

    [HttpPut("{tag}/translations/{key}")]
    public async Task<IActionResult> SetTranslation(string tag, string key, SetTranslationRequest request, CancellationToken cancellationToken)
    {
        await sender.Send(new SetTranslationCommand(tag, key, request.Text ?? string.Empty), cancellationToken);
        return NoContent();
    }

    // Every member optional: access is decided in the Application pipeline before any validation (spec 0002, AC-9).
    public sealed record AddLanguageRequest(string? Tag, string? Name);

    public sealed record SetTranslationRequest(string? Text);
}
