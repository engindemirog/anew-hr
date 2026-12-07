using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Integrations;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.SecondFactors;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Integrations;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Webhooks.Commands.EnableWebhookEndpoint;

/// <summary>
/// An Administrator enables a <i>Disabled</i> endpoint with a current authenticator code (spec 0024, AC-8): events are
/// queued for it again from then on; nothing missed meanwhile is sent. Its address is judged again first (AC-2).
/// </summary>
public sealed record EnableWebhookEndpointCommand(Guid EndpointId, string Code) : IRequest<WebhookEndpointChanged>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];

    /// <summary>The code is a credential: never printed.</summary>
    public override string ToString() => $"{nameof(EnableWebhookEndpointCommand)} {{ EndpointId = {EndpointId} }}";
}

public sealed class EnableWebhookEndpointCommandValidator : AbstractValidator<EnableWebhookEndpointCommand>
{
    public EnableWebhookEndpointCommandValidator() =>
        RuleFor(c => c.Code).Cascade(CascadeMode.Stop)
            .Must(code => !string.IsNullOrWhiteSpace(code)).WithMessage("validation.required")
            .Must(code => code.Length <= 32).WithMessage("validation.code");
}

/// <summary>
/// In order: the endpoint (404 / deleted / not disabled, before any code is asked); its address judged again; the fresh
/// code; then one transaction with the conditional change and its record.
/// </summary>
public sealed class EnableWebhookEndpointCommandHandler(
    ICurrentUser currentUser,
    IUserRepository users,
    ISecondFactorRepository secondFactors,
    ISignInThrottleRepository throttles,
    ITotp totp,
    ISecretProtector secretProtector,
    WebhookDestinations destinations,
    IWebhookEndpointRepository endpoints,
    IWebhookEndpointChangeLog changeLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<EnableWebhookEndpointCommand, WebhookEndpointChanged>
{
    public async Task<WebhookEndpointChanged> Handle(EnableWebhookEndpointCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);
        WebhookEndpointState endpoint = await endpoints.FindAsync(request.EndpointId, cancellationToken) ?? throw new NotFoundException();
        if (endpoint.Status != WebhookEndpointStatus.Disabled)
        {
            throw new ConflictException(endpoint.Status == WebhookEndpointStatus.Deleted ? ConflictException.WebhookDeleted : ConflictException.WebhookAlreadyChanged);
        }

        if (!WebhookAddress.TryParse(endpoint.Url, out WebhookAddress? address, out _))
        {
            throw new WebhookAddressRefusedException(WebhookAddressRefusedException.NotAllowed);
        }

        await WebhookRules.RequireAllowedAsync(destinations, address, cancellationToken);
        DateTimeOffset now = timeProvider.GetUtcNow();
        await new FreshCodeCheck(throttles, secondFactors, totp, secretProtector)
            .RequireAsync(user, await secondFactors.FindAsync(user.Id, cancellationToken), request.Code, now, cancellationToken);

        return await unitOfWork.InTransactionAsync(
            async ct =>
            {
                if (await endpoints.ChangeStatusAsync(request.EndpointId, [WebhookEndpointStatus.Disabled], WebhookEndpointStatus.Active, user.Id, now, ct) is not true)
                {
                    throw await WebhookRules.RefusalAsync(endpoints, request.EndpointId, ct);
                }

                changeLog.Append(new WebhookEndpointChangeRecord(Guid.CreateVersion7(now), tenantId, user.Id, request.EndpointId, WebhookEndpointChangeKind.Enabled, now));
                await unitOfWork.SaveChangesAsync(ct);
                return new WebhookEndpointChanged(request.EndpointId, WebhookEndpointStatus.Active, now);
            },
            cancellationToken);
    }
}
