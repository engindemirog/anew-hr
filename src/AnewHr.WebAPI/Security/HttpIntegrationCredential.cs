using AnewHr.Application.Common.Security;
using Microsoft.Extensions.Primitives;

namespace AnewHr.WebAPI.Security;

/// <summary>
/// Spec 0023: the integration key a request presents — <c>Authorization: Bearer &lt;key&gt;</c>, on the integration
/// API's addresses only (<see cref="PathPrefix"/>). Never the address's query string (addresses reach server and proxy
/// logs), never a cookie or another header. Anything but exactly one header holding exactly one key is "none".
/// The value is never logged here or kept beyond the parsed key, whose text form prints nothing.
/// </summary>
public sealed class HttpIntegrationCredential(IHttpContextAccessor accessor) : IIntegrationCredential
{
    public const string PathPrefix = "/api/integration/";

    private const string Scheme = "Bearer ";

    public IntegrationKeyText? Presented
    {
        get
        {
            HttpRequest? request = accessor.HttpContext?.Request;
            if (request is null || !IsIntegrationPath(request.Path))
            {
                return null;
            }

            StringValues values = request.Headers.Authorization;
            if (values.Count != 1 || values[0] is not { } header || !header.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return IntegrationKeyText.TryParse(header[Scheme.Length..], out IntegrationKeyText? key) ? key : null;
        }
    }

    public static bool IsIntegrationPath(PathString path) =>
        path.StartsWithSegments(PathPrefix.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
}
