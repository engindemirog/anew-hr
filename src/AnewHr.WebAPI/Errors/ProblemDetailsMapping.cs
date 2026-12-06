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
            NotFoundException => (StatusCodes.Status404NotFound, NotFoundException.Code, null),
            ConflictException e => (StatusCodes.Status409Conflict, e.Code, null),
            // Spec 0020: a bulk move refused whole, with every refused application (business id only when found).
            BulkMoveRefusedException => (StatusCodes.Status409Conflict, BulkMoveRefusedException.Code, null),
            // Spec 0022: an import refused whole — rows (with the list) or capacity as a conflict, a file or request as a bad request.
            ImportRefusedException { Code: ImportRefusedException.RowsRefused or ImportRefusedException.TooManyApplications } e => (StatusCodes.Status409Conflict, e.Code, null),
            ImportRefusedException e => (StatusCodes.Status400BadRequest, e.Code, null),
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

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem, Exception = exception });
    }

    private static Dictionary<string, string[]> Errors(ValidationException exception) =>
        (exception.Errors ?? [])
            .GroupBy(e => JsonName(e.Property))
            .ToDictionary(g => g.Key, g => g.SelectMany(e => e.Errors ?? []).Distinct().ToArray());

    private static string JsonName(string? property) =>
        string.IsNullOrEmpty(property) ? string.Empty : char.ToLowerInvariant(property[0]) + property[1..];
}
