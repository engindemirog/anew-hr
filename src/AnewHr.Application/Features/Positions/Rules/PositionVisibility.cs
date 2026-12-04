using AnewHr.Application.Common.Errors;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Domain.Identity;

namespace AnewHr.Application.Features.Positions.Rules;

/// <summary>
/// The Hiring Manager row rule (spec 0008, Requirement 8; docs/security.md, Row-level rules): HR
/// Specialists and HR Managers see every position of their organization, a Hiring Manager only those
/// naming them. Every position request reads through this one rule; any other role sees nothing.
/// </summary>
public sealed class PositionVisibility(ICurrentUser currentUser)
{
    public PositionScope Scope => currentUser.Role switch
    {
        Role.HrSpecialist or Role.HrManager => PositionScope.All,
        Role.HiringManager => PositionScope.NamingHiringManager(currentUser.UserId ?? throw new AuthenticationFailedException(AuthenticationFailedException.SessionRequired)),
        _ => throw new AccessDeniedException(), // default deny, behind the pipeline's role check
    };
}
