using AnewHr.Application.Features.IntegrationApi;

namespace AnewHr.Application.Common.Persistence;

/// <summary>A position named by the integration API: its id and business id only.</summary>
public sealed record IntegrationPositionRef(Guid Id, string BusinessId);

/// <summary>One application of a page and its keyset position.</summary>
public sealed record IntegrationApplicationRow(IntegrationApplicationView View, DateTimeOffset AppliedAt, Guid Id);

/// <summary>
/// The integration API's reads (spec 0023), inside the key's organization only (the tenant filter, A7, with the
/// organization from the verified key). Keyset pages, projected straight from the database into masked views.
/// </summary>
public interface IIntegrationReadRepository
{
    /// <summary>Open and Closed positions after <paramref name="after"/>, in business-id order (year, number); at most <paramref name="take"/>.</summary>
    Task<IReadOnlyList<(IntegrationPositionView View, int Year, int Number)>> PositionsAsync((int Year, int Number)? after, int take, CancellationToken cancellationToken);

    /// <summary>The Open or Closed position with this business id; a Draft, an unknown or another organization's is none alike.</summary>
    Task<IntegrationPositionRef?> FindPositionAsync(string businessId, CancellationToken cancellationToken);

    /// <summary>
    /// The position's applications after <paramref name="after"/>, oldest first (applied time, then id, as the board),
    /// leaving out those whose candidate's retention end is before <paramref name="today"/>; at most <paramref name="take"/>.
    /// </summary>
    Task<IReadOnlyList<IntegrationApplicationRow>> ApplicationsAsync(Guid positionId, DateOnly today, (DateTimeOffset AppliedAt, Guid Id)? after, int take, CancellationToken cancellationToken);
}
