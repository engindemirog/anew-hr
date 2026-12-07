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

namespace AnewHr.Application.Features.Webhooks.Commands.RegisterWebhookEndpoint;

/// <summary>
/// An Administrator registers a webhook endpoint (spec 0024, Requirement 1, AC-1): a name, an <c>https</c> address whose
/// host resolves only to public addresses, one or both events, and a current authenticator code. The answer holds the
/// signing secret, once. Administrators only.
/// </summary>
public sealed record RegisterWebhookEndpointCommand(string Name, string Url, IReadOnlyList<string> Events, string Code)
    : IRequest<RegisteredWebhookEndpoint>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];

    /// <summary>The address (its query string) and the code never reach a log (MVC logs arguments at Trace; Known traps, spec 0010).</summary>
    public override string ToString() => $"{nameof(RegisterWebhookEndpointCommand)} {{ Events = {Events?.Count ?? 0} }}";
}

/// <summary>The new endpoint's id and its signing secret — the only answer that ever holds it (AC-1). No text form prints it.</summary>
public sealed record RegisteredWebhookEndpoint(Guid Id, string Secret)
{
    public override string ToString() => $"{nameof(RegisteredWebhookEndpoint)} {{ Id = {Id} }}";
}

public sealed class RegisterWebhookEndpointCommandValidator : AbstractValidator<RegisterWebhookEndpointCommand>
{
    public RegisterWebhookEndpointCommandValidator()
    {
        RuleFor(c => c.Name).Cascade(CascadeMode.Stop)
            .Must(n => WebhookRules.NameOf(n).Length > 0).WithMessage("validation.required")
            .Must(WebhookRules.NameFits).WithMessage("validation.too-long")
            .Must(WebhookRules.NameIsOneLine).WithMessage(WebhookRules.NameLineBreak);
        RuleFor(c => c.Url).Must(u => WebhookAddress.ErrorOf(u) is null).WithMessage(c => WebhookAddress.ErrorOf(c.Url) ?? string.Empty);
        RuleFor(c => c.Events).Cascade(CascadeMode.Stop)
            .Must(e => e is { Count: > 0 }).WithMessage(WebhookRules.EventRequired)
            .Must(e => e.All(v => WebhookRules.TryParseEvent(v, out _)) && e.Distinct(StringComparer.Ordinal).Count() == e.Count)
            .WithMessage(WebhookRules.EventUnknown);
        RuleFor(c => c.Code).Cascade(CascadeMode.Stop)
            .Must(code => !string.IsNullOrWhiteSpace(code)).WithMessage("validation.required")
            .Must(code => code.Length <= 32).WithMessage("validation.code");
    }
}

/// <summary>
/// In order (plan 0024, A-3): the cap and the name are checked first, so a refusal there costs no code; then the address
/// is resolved and judged outside any transaction (at most 5 s); then the fresh code (<see cref="FreshCodeCheck"/>:
/// counted on the sign-in lock, accepted once); then, in one transaction under the organization's row lock, the cap and
/// the name again, a new secret sealed to the organization and the endpoint, the endpoint and its change record. Two
/// parallel registers of a 5th and 6th endpoint queue on the lock: one is refused.
/// </summary>
public sealed class RegisterWebhookEndpointCommandHandler(
    ICurrentUser currentUser,
    IUserRepository users,
    ISecondFactorRepository secondFactors,
    ISignInThrottleRepository throttles,
    ITotp totp,
    ISecretProtector secretProtector,
    WebhookDestinations destinations,
    IWebhookSecretSealer sealer,
    IWebhookEndpointRepository endpoints,
    IWebhookEndpointChangeLog changeLog,
    IAdministratorGuard guard,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<RegisterWebhookEndpointCommand, RegisteredWebhookEndpoint>
{
    public async Task<RegisteredWebhookEndpoint> Handle(RegisterWebhookEndpointCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        string name = WebhookRules.NameOf(request.Name);
        if (!WebhookAddress.TryParse(request.Url, out WebhookAddress? address, out _))
        {
            throw new ArgumentException("The address was not validated.", nameof(request));
        }

        HashSet<WebhookEventType> events = [.. request.Events.Select(e => WebhookRules.TryParseEvent(e, out WebhookEventType parsed) ? parsed : throw new ArgumentException("Unknown event.", nameof(request)))];
        User user = await users.FindAsync(currentUser.UserId!.Value, cancellationToken)
            ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionEnded);

        await RefuseUnavailableAsync(name, cancellationToken);
        await WebhookRules.RequireAllowedAsync(destinations, address, cancellationToken);
        DateTimeOffset now = timeProvider.GetUtcNow();
        await new FreshCodeCheck(throttles, secondFactors, totp, secretProtector)
            .RequireAsync(user, await secondFactors.FindAsync(user.Id, cancellationToken), request.Code, now, cancellationToken);

        WebhookSigningSecret secret = WebhookSigningSecret.Generate();
        Guid id = await unitOfWork.InTransactionAsync(
            async ct =>
            {
                await guard.LockOrganizationAsync(tenantId, ct);
                await RefuseUnavailableAsync(name, ct);
                Guid endpointId = Guid.CreateVersion7(now);
                var endpoint = new WebhookEndpoint(
                    endpointId,
                    tenantId,
                    name,
                    address.Text,
                    events.Contains(WebhookEventType.ApplicationCreated),
                    events.Contains(WebhookEventType.ApplicationStageChanged),
                    sealer.Seal(secret, tenantId, endpointId),
                    user.Id,
                    now);
                endpoints.Add(endpoint);
                changeLog.Append(new WebhookEndpointChangeRecord(Guid.CreateVersion7(now), tenantId, user.Id, endpointId, WebhookEndpointChangeKind.Registered, now));
                await unitOfWork.SaveChangesAsync(ct);
                return endpointId;
            },
            cancellationToken);
        return new RegisteredWebhookEndpoint(id, secret.Reveal());
    }

    private async Task RefuseUnavailableAsync(string name, CancellationToken cancellationToken)
    {
        if (await endpoints.CountNotDeletedAsync(cancellationToken) >= WebhookEndpoint.MaxNotDeleted)
        {
            throw new ConflictException(ConflictException.WebhookLimit);
        }

        if (await endpoints.NameInUseAsync(name, cancellationToken))
        {
            throw new ConflictException(ConflictException.WebhookNameTaken);
        }
    }
}
