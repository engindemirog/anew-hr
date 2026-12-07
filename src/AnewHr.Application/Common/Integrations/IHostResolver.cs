using System.Net;

namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// Resolves a webhook destination's host name (spec 0024, Clarify, The address): every address it answers, none when it
/// does not resolve. Bounded to <see cref="Timeout"/>; a lookup that takes longer counts as not resolved.
/// </summary>
public interface IHostResolver
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken);
}
