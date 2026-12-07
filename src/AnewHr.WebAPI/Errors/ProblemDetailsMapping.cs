using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Candidates.Import;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ConflictException = AnewHr.Application.Common.Errors.ConflictException;
using ValidationException = NArchitecture.Core.CrossCuttingConcerns.Exception.Types.ValidationException;

namespace AnewHr.WebAPI.Errors;

/// <summary>
/// Turns the Application's errors into ProblemDetails with a stable <c>code</c> the web app translates.
/// Anything else stays a bare 500 with no detail (spec 0001, AC-2).
/// </summary>
public sealed class ProblemDetailsMapping(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        (int status, string code, Dictionary<string, string[]>? errors) = exception switch
        {
            AuthenticationFailedException { Code: AuthenticationFailedException.Locked } e => (StatusCodes.Status423Locked, e.Code, (Dictionary<string, string[]>?)null),
            // Signed in with the password, but the second step is still due (spec 0004): known, not allowed yet.
            AuthenticationFailedException { Code: AuthenticationFailedException.SecondFactorRequired } e => (StatusCodes.Status403Forbidden, e.Code, null),
            AuthenticationFailedException e => (StatusCodes.Status401Unauthorized, e.Code, null),
            AccessDeniedException => (StatusCodes.Status403Forbidden, AccessDeniedException.Code, null),
            // Spec 0023, AC-8: one integration key's calls beyond its window; Retry-After says when to call again.
            RateLimitedException => (StatusCodes.Status429TooManyRequests, RateLimitedException.Code, null),
            NotFoundException => (StatusCodes.Status404NotFound, NotFoundException.Code, null),
            ConflictException e => (StatusCodes.Status409Conflict, e.Code, null),
            // Spec 0020: a bulk move refused whole, with every refused application (business id only when found).
            BulkMoveRefusedException => (StatusCodes.Status409Conflict, BulkMoveRefusedException.Code, null),
            // Spec 0022: an import refused whole — rows (with the list) or capacity as a conflict, a file or request as a bad request.
            ImportRefusedException { Code: ImportRefusedException.RowsRefused or ImportRefusedException.TooManyApplications } e => (StatusCodes.Status409Conflict, e.Code, null),
            ImportRefusedException e => (StatusCodes.Status400BadRequest, e.Code, null),
            // Spec 0024, AC-2: a webhook address whose destination is refused; the reason's code only, never the address.
            WebhookAddressRefusedException e => (StatusCodes.Status400BadRequest, e.Code, null),
            // Spec 0015: a CV file not kept, with its reason; nothing was stored or recorded.
            FileRefusedException e => (StatusCodes.Status400BadRequest, e.Code, null),
            // Spec 0015, AC-8: a stored CV that does not open is an error, never another person's file.
            CvUnreadableException => (StatusCodes.Status500InternalServerError, CvUnreadableException.Code, null),
            // Spec 0016: stored evidence that does not open is an error, never another row's words.
            MatchEvidenceUnreadableException => (StatusCodes.Status500InternalServerError, MatchEvidenceUnreadableException.Code, null),
            // Spec 0018: stored suggestion words that do not open are an error, never another suggestion's words.
            AnewHr.Application.Features.InterviewKits.KitSuggestionUnreadableException => (StatusCodes.Status500InternalServerError, AnewHr.Application.Features.InterviewKits.KitSuggestionUnreadableException.Code, null),
            // The engine gave no answer (spec 0014, AC-7): the reason is shown to the person; nothing was stored.
            EngineUnavailableException => (StatusCodes.Status503ServiceUnavailable, EngineUnavailableException.Code, null),
            ValidationException e => (StatusCodes.Status400BadRequest, "validation", Errors(e)),
            _ => (0, string.Empty, null),
        };
        if (status == 0)
        {
            return false;
        }

        if (exception is AuthenticationFailedException { Code: AuthenticationFailedException.SessionEnded })
        {
            Security.RefreshCookie.Clear(httpContext.Response);
        }

        httpContext.Response.StatusCode = status;
        var problem = new ProblemDetails { Status = status, Title = code };
        problem.Extensions["code"] = code;
        if (errors is not null)
        {
            problem.Extensions["errors"] = errors;
        }

        if (exception is BulkMoveRefusedException bulk)
        {
            problem.Extensions["refused"] = bulk.Refused.Select(r => new { applicationId = r.ApplicationId, businessId = r.BusinessId, code = r.Code }).ToArray();
        }

        if (exception is ImportRefusedException import)
        {
            // Row numbers, column keys and reason names only: never a value of the file (spec 0022, AC-5).
            if (import.Code == ImportRefusedException.RowsRefused)
            {
                problem.Extensions["refused"] = import.Refused.Select(r => new { row = r.Row, column = r.Column?.Key(), code = r.Reason.ToString() }).ToArray();
                problem.Extensions["more"] = import.More;
            }

            if (import.Row is { } row)
            {
                problem.Extensions["row"] = row;
            }

            if (import.PlacesLeft is { } places)
            {
                problem.Extensions["placesLeft"] = places;
            }
        }

        if (exception is EngineUnavailableException unavailable)
        {
            problem.Extensions["reason"] = unavailable.Reason.ToString();
        }

        if (Security.HttpIntegrationCredential.IsIntegrationPath(httpContext.Request.Path))
        {
            return await WriteIntegrationProblemAsync(httpContext, exception, problem, cancellationToken);
        }

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem, Exception = exception });
    }

    /// <summary>
    /// Spec 0023 (plan A-10): an integration API refusal is written whole here, without the per-request <c>traceId</c> the
    /// default writer adds, so equal refusals are byte-identical — every key failure is one 401 (AC-5), and a Draft, an
    /// unknown and another organization's position are one 404 (AC-4). A 401 names the scheme (<c>WWW-Authenticate:
    /// Bearer</c>, nothing about why); a 429 says when to call again (<c>Retry-After</c>, whole seconds).
    /// </summary>
    private static async ValueTask<bool> WriteIntegrationProblemAsync(HttpContext httpContext, Exception exception, ProblemDetails problem, CancellationToken cancellationToken)
    {
        if (problem.Status == StatusCodes.Status401Unauthorized)
        {
            httpContext.Response.Headers.WWWAuthenticate = "Bearer";
        }

        if (exception is RateLimitedException limited)
        {
            httpContext.Response.Headers.RetryAfter = ((long)limited.RetryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        await httpContext.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json", cancellationToken);
        return true;
    }

    private static Dictionary<string, string[]> Errors(ValidationException exception) =>
        (exception.Errors ?? [])
            .GroupBy(e => JsonName(e.Property))
            .ToDictionary(g => g.Key, g => g.SelectMany(e => e.Errors ?? []).Distinct().ToArray());

    private static string JsonName(string? property) =>
        string.IsNullOrEmpty(property) ? string.Empty : char.ToLowerInvariant(property[0]) + property[1..];
}
