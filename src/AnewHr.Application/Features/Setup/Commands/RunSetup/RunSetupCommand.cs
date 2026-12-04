using AnewHr.Application.Common.Security;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Setup.Commands.RunSetup;

/// <summary>Creates the installation's first tenant and its Administrator (spec 0002, Requirement 1).</summary>
public sealed record RunSetupCommand(string OrganizationName, string FullName, string Email, string Password)
    : IRequest<RunSetupResponse>, IAnonymousRequest
{
    // The password never appears in logs or exception text through the record's generated ToString (AC-11).
    public override string ToString() => $"{nameof(RunSetupCommand)} {{ OrganizationName = {OrganizationName} }}";
}

public sealed record RunSetupResponse(Guid TenantId);
