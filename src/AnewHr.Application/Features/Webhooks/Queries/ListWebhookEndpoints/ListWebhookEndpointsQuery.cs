using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Integrations;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Webhooks.Queries.ListWebhookEndpoints;

/// <summary>The organization's webhook endpoints (spec 0024, User experience): Administrators only.</summary>
public sealed record ListWebhookEndpointsQuery : IRequest<WebhookEndpointsView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed class ListWebhookEndpointsQueryHandler(IWebhookEndpointRepository endpoints)
    : IRequestHandler<ListWebhookEndpointsQuery, WebhookEndpointsView>
{
    public async Task<WebhookEndpointsView> Handle(ListWebhookEndpointsQuery request, CancellationToken cancellationToken) =>
        new(
            [.. (await endpoints.ListAsync(cancellationToken)).Select(WebhookEndpointView.Of)
                .OrderBy(v => v.Status == WebhookEndpointStatus.Deleted ? 1 : 0).ThenByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id)],
            WebhookEndpoint.MaxNotDeleted);
}
