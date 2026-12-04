using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.Positions.Commands.EditPosition;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Positions.Commands.OpenPosition;

/// <summary>Opens a Draft whose posting text is not blank (spec 0008, Requirement 6, AC-6). <see cref="Version"/> is the version it was confirmed on (Requirement 7).</summary>
public sealed record OpenPositionCommand(Guid PositionId, uint Version) : IRequest<PositionChanged>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];
}

public sealed class OpenPositionCommandHandler(PositionManagement management, TimeProvider timeProvider)
    : IRequestHandler<OpenPositionCommand, PositionChanged>
{
    public async Task<PositionChanged> Handle(OpenPositionCommand request, CancellationToken cancellationToken) =>
        new(await management.ChangeStatusAsync(
            request.PositionId,
            request.Version,
            PositionChangeKind.Opened,
            p => p.CanOpen ? null : p.Status == PositionStatus.Draft ? ConflictException.PostingTextRequired : ConflictException.PositionTransition,
            (p, now) => p.Open(now),
            timeProvider.GetUtcNow(),
            cancellationToken));
}
