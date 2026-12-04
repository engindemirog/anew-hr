using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Positions.Commands.EditPosition;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Positions.Commands.ReopenPosition;

/// <summary>Reopens a Closed position: hiring paused and resumed (spec 0008, Requirement 6, AC-6). <see cref="Version"/> is the version it was confirmed on (Requirement 7).</summary>
public sealed record ReopenPositionCommand(Guid PositionId, uint Version) : IRequest<PositionChanged>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed class ReopenPositionCommandHandler(PositionManagement management, TimeProvider timeProvider)
    : IRequestHandler<ReopenPositionCommand, PositionChanged>
{
    public async Task<PositionChanged> Handle(ReopenPositionCommand request, CancellationToken cancellationToken) =>
        new(await management.ChangeStatusAsync(
            request.PositionId,
            request.Version,
            PositionChangeKind.Reopened,
            p => p.CanReopen ? null : ConflictException.PositionTransition,
            (p, now) => p.Reopen(now),
            timeProvider.GetUtcNow(),
            cancellationToken));
}
