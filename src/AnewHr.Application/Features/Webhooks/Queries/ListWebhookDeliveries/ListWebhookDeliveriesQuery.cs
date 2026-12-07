using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Webhooks.Queries.ListWebhookDeliveries;

/// <summary>An endpoint's newest 100 deliveries (spec 0024, AC-7): Administrators only; another organization's is not found.</summary>
public sealed record ListWebhookDeliveriesQuery(Guid EndpointId) : IRequest<WebhookDeliveriesView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed class ListWebhookDeliveriesQueryHandler(IWebhookEndpointRepository endpoints, IWebhookDeliveryLogReader log)
    : IRequestHandler<ListWebhookDeliveriesQuery, WebhookDeliveriesView>
{
    public async Task<WebhookDeliveriesView> Handle(ListWebhookDeliveriesQuery request, CancellationToken cancellationToken)
    {
        WebhookEndpointState endpoint = await endpoints.FindAsync(request.EndpointId, cancellationToken) ?? throw new NotFoundException();
        IReadOnlyList<WebhookDeliveryRow> deliveries = await log.NewestAsync(endpoint.Id, IWebhookDeliveryLogReader.Shown, cancellationToken);
        return new WebhookDeliveriesView(
            new WebhookEndpointSummary(endpoint.Id, endpoint.Name, WebhookAddress.DisplayOf(endpoint.Url), endpoint.Status),
            deliveries,
            IWebhookDeliveryLogReader.Shown);
    }
}
