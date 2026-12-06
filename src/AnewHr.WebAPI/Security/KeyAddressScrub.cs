using AnewHr.Application.Common.Security;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace AnewHr.WebAPI.Security;

/// <summary>
/// Spec 0023 (AC-5, AC-9; plan A-9): a key is accepted only in the <c>Authorization</c> header, and one sent in the
/// address must not be written anywhere. This decorator of the host's <see cref="IHttpContextFactory"/> runs before the
/// host logs "Request starting" and before anything reads the request: every query parameter whose name or value holds
/// the key marker (<c>anhr_</c>, case ignored, also percent-encoded) is dropped from the query string and the raw target.
/// The call then goes on without it — on the integration API that is "no key", the uniform 401.
/// </summary>
public sealed class KeyAddressScrub(IHttpContextFactory inner) : IHttpContextFactory
{
    public HttpContext Create(IFeatureCollection featureCollection)
    {
        if (featureCollection.Get<IHttpRequestFeature>() is { } request)
        {
            request.QueryString = Scrub(request.QueryString);
            int query = request.RawTarget.IndexOf('?', StringComparison.Ordinal);
            if (query >= 0)
            {
                request.RawTarget = request.RawTarget[..query] + Scrub(request.RawTarget[query..]);
            }
        }

        return inner.Create(featureCollection);
    }

    public void Dispose(HttpContext httpContext) => inner.Dispose(httpContext);

    /// <summary>The query string (with its leading <c>?</c>, or empty) without the parameters that hold the marker.</summary>
    public static string Scrub(string? queryString)
    {
        if (string.IsNullOrEmpty(queryString) || !HoldsMarker(queryString))
        {
            return queryString ?? string.Empty;
        }

        string[] kept = [.. queryString.TrimStart('?').Split('&').Where(part => !HoldsMarker(part))];
        return kept.Length == 0 ? string.Empty : "?" + string.Join('&', kept);
    }

    private static bool HoldsMarker(string text)
    {
        if (text.Contains(IntegrationKeyText.Marker, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!text.Contains('%', StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            return Uri.UnescapeDataString(text.Replace('+', ' ')).Contains(IntegrationKeyText.Marker, StringComparison.OrdinalIgnoreCase);
        }
        catch (UriFormatException)
        {
            return true;
        }
    }
}
