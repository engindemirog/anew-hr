using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Webhooks.Commands.DeleteWebhookEndpoint;

/// <summary>
/// An Administrator deletes an endpoint, <i>Active</i> or <i>Disabled</i> (spec 0024, AC-8; no code; cannot be undone):
/// as disable, and its sealed signing secret is removed from the database. Its delivery log stays. A deleted endpoint is
/// refused as deleted (409); another organization's is not found (404).
/// </summary>
public sealed record DeleteWebhookEndpointCommand(Guid EndpointId) : IRequest<WebhookEndpointChanged>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

/// <summary>One transaction: the conditional status change (secret nulled), the cancellation of pending deliveries, the record.</summary>
public sealed class DeleteWebhookEndpointCommandHandler(
    ICurrentUser currentUser,
    IWebhookEndpointRepository endpoints,
    IWebhookEndpointChangeLog changeLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<DeleteWebhookEndpointCommand, WebhookEndpointChanged>
{
    public async Task<WebhookEndpointChanged> Handle(DeleteWebhookEndpointCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        Guid actor = currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        DateTimeOffset now = timeProvider.GetUtcNow();
        return await unitOfWork.InTransactionAsync(
            async ct =>
            {
                if (await endpoints.ChangeStatusAsync(request.EndpointId, [WebhookEndpointStatus.Active, WebhookEndpointStatus.Disabled], WebhookEndpointStatus.Deleted, actor, now, ct) is not true)
                {
                    throw await WebhookRules.RefusalAsync(endpoints, request.EndpointId, ct);
                }

                await endpoints.CancelPendingAsync(request.EndpointId, ct);
                changeLog.Append(new WebhookEndpointChangeRecord(Guid.CreateVersion7(now), tenantId, actor, request.EndpointId, WebhookEndpointChangeKind.Deleted, now));
                await unitOfWork.SaveChangesAsync(ct);
                return new WebhookEndpointChanged(request.EndpointId, WebhookEndpointStatus.Deleted, now);
            },
            cancellationToken);
    }
}
