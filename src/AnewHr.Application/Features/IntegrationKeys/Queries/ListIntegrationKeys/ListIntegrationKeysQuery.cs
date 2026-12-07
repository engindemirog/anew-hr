using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Identity;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.IntegrationKeys.Queries.ListIntegrationKeys;

/// <summary>The organization's integration keys (spec 0023, Requirement 1): Administrators only.</summary>
public sealed record ListIntegrationKeysQuery : IRequest<IntegrationKeysView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed class ListIntegrationKeysQueryHandler(IIntegrationKeyRepository keys, TimeProvider timeProvider)
    : IRequestHandler<ListIntegrationKeysQuery, IntegrationKeysView>
{
    public async Task<IntegrationKeysView> Handle(ListIntegrationKeysQuery request, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        IntegrationKeyView[] views = [.. (await keys.ListAsync(cancellationToken)).Select(row => ViewOf(row, now))];
        return new IntegrationKeysView(
            [.. views.OrderBy(v => v.Status == IntegrationKeyStatus.Active ? 0 : 1).ThenByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id)],
            IntegrationKey.MaxActive);
    }

    public static IntegrationKeyView ViewOf(IntegrationKeyRow row, DateTimeOffset now) =>
        new(
            row.Id,
            row.Name,
            row.PublicId,
            [.. new[] { (row.ReadPositions, IntegrationPermission.ReadPositions), (row.ReadApplications, IntegrationPermission.ReadApplications) }.Where(p => p.Item1).Select(p => p.Item2)],
            row.CreatedAt,
            row.CreatedByName,
            row.ExpiresAt,
            row.RevokedAt is not null ? IntegrationKeyStatus.Revoked : now < row.ExpiresAt ? IntegrationKeyStatus.Active : IntegrationKeyStatus.Expired,
            row.RevokedAt,
            row.RevokedByName,
            row.LastUsedAt);
}
