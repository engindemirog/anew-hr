using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Audit;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.IntegrationKeys.Commands.RevokeIntegrationKey;

/// <summary>
/// An Administrator revokes a key (spec 0023, Requirement 2, AC-2): at once and for good — the next call with it is
/// refused. No code is asked: revoking only removes access. Revoking a revoked key is refused (409); another
/// organization's key is not found (404). An expired key may be revoked too (the screen offers it for active keys).
/// </summary>
public sealed record RevokeIntegrationKeyCommand(Guid KeyId) : IRequest<RevokedIntegrationKey>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.Admin];
}

public sealed record RevokedIntegrationKey(Guid Id, DateTimeOffset RevokedAt);

/// <summary>One conditional update and the change record, in one transaction.</summary>
public sealed class RevokeIntegrationKeyCommandHandler(
    ICurrentUser currentUser,
    IIntegrationKeyRepository keys,
    IIntegrationKeyChangeLog changeLog,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<RevokeIntegrationKeyCommand, RevokedIntegrationKey>
{
    public async Task<RevokedIntegrationKey> Handle(RevokeIntegrationKeyCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = currentUser.TenantId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        Guid actor = currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired);
        DateTimeOffset now = timeProvider.GetUtcNow();
        return await unitOfWork.InTransactionAsync(
            async ct =>
            {
                switch (await keys.RevokeAsync(request.KeyId, actor, now, ct))
                {
                    case null:
                        throw new NotFoundException();
                    case false:
                        throw new ConflictException(ConflictException.IntegrationKeyAlreadyRevoked);
                }

                changeLog.Append(new IntegrationKeyChangeRecord(Guid.CreateVersion7(now), tenantId, actor, request.KeyId, IntegrationKeyChangeKind.Revoked, now));
                await unitOfWork.SaveChangesAsync(ct);
                return new RevokedIntegrationKey(request.KeyId, now);
            },
            cancellationToken);
    }
}
