using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Integrations;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Webhooks.Commands.DisableWebhookEndpoint;

/// <summary>
/// An Administrator disables an <i>Active</i> endpoint (spec 0024, AC-8; no code — disabling only stops data leaving):
/// no new event is queued for it and its pending deliveries are cancelled. A deleted endpoint is refused as deleted, one
/// already disabled as changed meanwhile (409); another organization's is not found (404).
/// </summary>
public sealed record DisableWebhookEndpointCommand(Guid EndpointId) : IRequest<WebhookEndpointChanged>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

/// <summary>
/// One transaction: the conditional status change (which waits for an action's share lock on the endpoint, so an event
/// queued before is cancelled here and none is queued after), the cancellation of its pending deliveries (a claimed one
/// loses its lease token: the worker checks it before sending and its finish does not apply), the change record.
/// </summary>
public sealed class DisableWebhookEndpointCommandHandler(
    ICurrentUser currentUser,
    IWebhookEndpointRepository endpoints,
    IWebhookEndpointChangeLog changeLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<DisableWebhookEndpointCommand, WebhookEndpointChanged>
{
    public async Task<WebhookEndpointChanged> Handle(DisableWebhookEndpointCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        Guid actor = currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        DateTimeOffset now = timeProvider.GetUtcNow();
        return await unitOfWork.InTransactionAsync(
            async ct =>
            {
                if (await endpoints.ChangeStatusAsync(request.EndpointId, [WebhookEndpointStatus.Active], WebhookEndpointStatus.Disabled, actor, now, ct) is not true)
                {
                    throw await WebhookRules.RefusalAsync(endpoints, request.EndpointId, ct);
                }

                await endpoints.CancelPendingAsync(request.EndpointId, ct);
                changeLog.Append(new WebhookEndpointChangeRecord(Guid.CreateVersion7(now), tenantId, actor, request.EndpointId, WebhookEndpointChangeKind.Disabled, now));
                await unitOfWork.SaveChangesAsync(ct);
                return new WebhookEndpointChanged(request.EndpointId, WebhookEndpointStatus.Disabled, now);
            },
            cancellationToken);
    }
}
