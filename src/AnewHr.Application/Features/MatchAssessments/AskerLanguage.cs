using AnewHr.Application.Features.Auth.Queries.GetCurrentUser;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.MatchAssessments;

/// <summary>The language the person asking reads: explanations are written in it (spec 0016; BR-12d).</summary>
public interface IAskerLanguage
{
    Task<string> TagAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Identity's own answer (A5: through its query, never its repositories): the person's chosen language while the
/// organization offers it, else the organization's default, else English — the language their screen shows.
/// </summary>
public sealed class AskerLanguage(ISender sender) : IAskerLanguage
{
    public async Task<string> TagAsync(CancellationToken cancellationToken) =>
        (await sender.Send(new GetCurrentUserQuery(), cancellationToken)).Language;
}
