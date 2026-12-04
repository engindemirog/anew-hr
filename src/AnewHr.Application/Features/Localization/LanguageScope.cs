using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Localization;

namespace AnewHr.Application.Features.Localization;

/// <summary>What the language requests share: the signed-in person's organization and a tag as stored.</summary>
internal static class LanguageScope
{
    public static Guid TenantOf(ICurrentUser currentUser) =>
        currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);

    /// <summary>The tag in its stored case; a value that is no tag addresses nothing (404).</summary>
    public static string TagOrNotFound(string? tag) =>
        LanguageTag.TryNormalize(tag, out string normalized) ? normalized : throw new NotFoundException();
}
