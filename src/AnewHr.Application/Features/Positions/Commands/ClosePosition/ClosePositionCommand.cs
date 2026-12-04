using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Positions.Commands.EditPosition;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Positions.Commands.ClosePosition;

/// <summary>Closes a Draft or an Open position (spec 0008, Requirement 6, AC-6); a draft made by mistake is retired this way. <see cref="Version"/> is the version it was confirmed on (Requirement 7).</summary>
public sealed record ClosePositionCommand(Guid PositionId, uint Version) : IRequest<PositionChanged>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed class ClosePositionCommandHandler(PositionManagement management, TimeProvider timeProvider)
    : IRequestHandler<ClosePositionCommand, PositionChanged>
{
    public async Task<PositionChanged> Handle(ClosePositionCommand request, CancellationToken cancellationToken) =>
        new(await management.ChangeStatusAsync(
            request.PositionId,
            request.Version,
            PositionChangeKind.Closed,
            p => p.CanClose ? null : ConflictException.PositionTransition,
            (p, now) => p.Close(now),
            timeProvider.GetUtcNow(),
            cancellationToken));
}
