using System.Text.RegularExpressions;
using AnewHr.Application.Common.Security;
using Microsoft.AspNetCore.Http.Features;

namespace AnewHr.WebAPI.Security;

/// <summary>
/// Spec 0023 (AC-5, AC-9; plan A-9, fix round 1 — review L-2 = VERIFY F-1): a key is accepted only in the
/// <c>Authorization</c> header, and one sent in the address must not be written anywhere. This decorator of the host's
/// <see cref="IHttpContextFactory"/> runs before the host logs "Request starting", before routing and MVC log the route
/// values and action arguments, and before anything reads the request. It rewrites the request's path, query string and
/// raw target:
/// <list type="bullet">
/// <item>on the integration API (<see cref="HttpIntegrationCredential.PathPrefix"/>) only the <c>pageSize</c> and
/// <c>after</c> query parameters are kept — the only inputs it reads — and every other parameter is dropped;</item>
/// <item>on every path, a query parameter whose name or value, and a path segment that, holds the key marker
/// (<c>anhr_</c>, case ignored) or a key's shape without the marker (12 public-id characters, <c>_</c>, 43 base64url
/// characters, standing alone) is dropped (a parameter) or replaced by <see cref="Redacted"/> (a segment).</item>
/// </list>
/// Each text is checked as sent and after each of up to <see cref="MaxDecodes"/> percent-decodings; a text that still
/// decodes further after that is treated as holding a key (fail closed). The call then goes on without it — on the
/// integration API that is "no key", the uniform 401, or a position named <c>redacted</c>, "not found".
/// Residual: a request line the server refuses before a request exists (Kestrel's bad request) is not seen here
/// (<c>docs/security.md</c>).
/// </summary>
public sealed partial class KeyAddressScrub(IHttpContextFactory inner) : IHttpContextFactory
{
    /// <summary>What a path segment holding a key becomes.</summary>
    public const string Redacted = "redacted";

    /// <summary>How many times a text is percent-decoded before it is judged; one that decodes further is refused.</summary>
    public const int MaxDecodes = 3;

    private static readonly string[] IntegrationParameters = ["pageSize", "after"];

    public HttpContext Create(IFeatureCollection featureCollection)
    {
        if (featureCollection.Get<IHttpRequestFeature>() is { } request)
        {
            request.Path = ScrubPath(request.Path);
            bool integration = HttpIntegrationCredential.IsIntegrationPath(new PathString(request.Path));
            request.QueryString = Scrub(request.QueryString, integration);
            string target = request.RawTarget ?? string.Empty;
            int query = target.IndexOf('?', StringComparison.Ordinal);
            request.RawTarget = query >= 0
                ? ScrubPath(target[..query]) + Scrub(target[query..], integration)
                : ScrubPath(target);
        }

        return inner.Create(featureCollection);
    }

    public void Dispose(HttpContext httpContext) => inner.Dispose(httpContext);

    /// <summary>The query string (with its leading <c>?</c>, or empty) without the parameters that hold a key.</summary>
    public static string Scrub(string? queryString) => Scrub(queryString, integrationPath: false);

    /// <summary>
    /// The query string (with its leading <c>?</c>, or empty) without the parameters that hold a key; on the integration
    /// API also without every parameter but <c>pageSize</c> and <c>after</c>.
    /// </summary>
    public static string Scrub(string? queryString, bool integrationPath)
    {
        if (string.IsNullOrEmpty(queryString))
        {
            return string.Empty;
        }

        string[] parts = queryString.TrimStart('?').Split('&');
        string[] kept = [.. parts.Where(part => !HoldsKey(part, form: true) && (!integrationPath || IsIntegrationParameter(part)))];
        return kept.Length == parts.Length ? queryString : kept.Length == 0 ? string.Empty : "?" + string.Join('&', kept);
    }

    /// <summary>The path with every segment that holds a key replaced by <see cref="Redacted"/>.</summary>
    public static string ScrubPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return path ?? string.Empty;
        }

        string[] segments = path.Split('/');
        bool changed = false;
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i].Length > 0 && HoldsKey(segments[i], form: false))
            {
                segments[i] = Redacted;
                changed = true;
            }
        }

        return changed ? string.Join('/', segments) : path;
    }

    private static bool IsIntegrationParameter(string part)
    {
        int equals = part.IndexOf('=', StringComparison.Ordinal);
        string name = Uri.UnescapeDataString((equals >= 0 ? part[..equals] : part).Replace('+', ' '));
        return IntegrationParameters.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether the text holds the marker or a key's shape as sent or after any of up to <see cref="MaxDecodes"/>
    /// percent-decodings (a query part's <c>+</c> read as a space first); a text that still decodes further, or that a
    /// pattern cannot judge in time, counts as holding one.
    /// </summary>
    private static bool HoldsKey(string text, bool form)
    {
        string current = form ? text.Replace('+', ' ') : text;
        for (int decodes = 0; ; decodes++)
        {
            if (Suspicious(current))
            {
                return true;
            }

            if (!current.Contains('%', StringComparison.Ordinal))
            {
                return false;
            }

            string next = Uri.UnescapeDataString(current);
            if (next == current)
            {
                return false;
            }

            if (decodes == MaxDecodes)
            {
                return true;
            }

            current = next;
        }
    }

    private static bool Suspicious(string text)
    {
        if (text.Contains(IntegrationKeyText.Marker, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        try
        {
            return KeyShape().IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }

    /// <summary>
    /// A key without its marker, standing alone (not inside a longer run of base64url characters, so a continuation
    /// marker that happens to hold an underscore is not taken for one): 12 letters or digits (case ignored), <c>_</c>, 43
    /// base64url characters. Fixed-length pieces: linear, with a match timeout all the same.
    /// </summary>
    [GeneratedRegex("(?<![A-Za-z0-9_-])[0-9A-Za-z]{12}_[A-Za-z0-9_-]{43}(?![A-Za-z0-9_-])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyShape();
}
