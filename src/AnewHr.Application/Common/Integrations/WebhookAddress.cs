using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// A webhook endpoint's address (spec 0024, Clarify, The address; AC-1): an absolute <c>https</c> address of at most
/// 2048 characters with a host (a DNS name or an IP literal) and an optional port; no user name or password, no
/// fragment. Kept as typed (surrounding white space trimmed). It is never printed: <see cref="ToString"/> answers
/// <c>[address]</c>, and <see cref="Display"/> leaves out the query string (receivers sometimes put a token there).
/// </summary>
public sealed class WebhookAddress
{
    public const int MaxLength = 2048;

    public const string Required = "validation.required";
    public const string TooLong = "validation.too-long";
    public const string NotHttps = "webhooks.address-not-https";
    public const string Invalid = "webhooks.address-invalid";
    public const string UserInfo = "webhooks.address-user-info";
    public const string Fragment = "webhooks.address-fragment";

    private WebhookAddress(string text, Uri uri)
    {
        Text = text;
        Uri = uri;
    }

    /// <summary>The address as stored.</summary>
    public string Text { get; }

    /// <summary>The parsed address the sender uses: the same object whose host was checked.</summary>
    public Uri Uri { get; }

    /// <summary>The host to resolve: a DNS name in its ASCII form, or an IP literal without brackets.</summary>
    public string Host => Uri.HostNameType == UriHostNameType.IPv6 ? Uri.DnsSafeHost.Trim('[', ']') : Uri.IdnHost;

    public int Port => Uri.Port;

    /// <summary>The address when its host is an IP literal; none for a DNS name.</summary>
    public IPAddress? Literal =>
        Uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 && IPAddress.TryParse(Host, out IPAddress? address) ? address : null;

    /// <summary>As shown to Administrators: everything before the query, and <c>?…</c> when there is one.</summary>
    public string Display => DisplayOf(Text);

    /// <summary>The shown form of a stored address: never its query string.</summary>
    public static string DisplayOf(string text)
    {
        int query = text.IndexOf('?', StringComparison.Ordinal);
        return query < 0 ? text : string.Concat(text.AsSpan(0, query), "?…");
    }

    /// <summary>Parses <paramref name="text"/>; on refusal <paramref name="error"/> holds the reason's code.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out WebhookAddress? address, [NotNullWhen(false)] out string? error)
    {
        address = null;
        string trimmed = (text ?? string.Empty).Trim();
        error = Check(trimmed, out Uri? uri);
        if (error is not null)
        {
            return false;
        }

        address = new WebhookAddress(trimmed, uri!);
        return true;
    }

    /// <summary>The refusal code of <paramref name="text"/>, none when it is a valid address.</summary>
    public static string? ErrorOf(string? text) => TryParse(text, out _, out string? error) ? null : error;

    private static string? Check(string text, out Uri? uri)
    {
        uri = null;
        if (text.Length == 0)
        {
            return Required;
        }

        if (text.Length > MaxLength)
        {
            return TooLong;
        }

        if (text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\'))
        {
            return Invalid;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? parsed) || parsed.IsFile || parsed.IsUnc)
        {
            return text.StartsWith("http:", StringComparison.OrdinalIgnoreCase) ? NotHttps : Invalid;
        }

        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
        {
            return NotHttps;
        }

        if (parsed.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6) || string.IsNullOrEmpty(parsed.Host))
        {
            return Invalid;
        }

        if (!string.IsNullOrEmpty(parsed.UserInfo) || AuthorityOf(text).Contains('@'))
        {
            return UserInfo;
        }

        if (text.Contains('#', StringComparison.Ordinal))
        {
            return Fragment;
        }

        uri = parsed;
        return null;
    }

    /// <summary>The raw authority as typed (between <c>://</c> and the first <c>/</c>, <c>?</c>, <c>#</c> or <c>\</c>).</summary>
    private static ReadOnlySpan<char> AuthorityOf(string text)
    {
        int start = text.IndexOf("://", StringComparison.Ordinal);
        ReadOnlySpan<char> rest = start < 0 ? text.AsSpan() : text.AsSpan(start + 3);
        int end = rest.IndexOfAny("/?#\\");
        return end < 0 ? rest : rest[..end];
    }

    public override string ToString() => "[address]";
}
