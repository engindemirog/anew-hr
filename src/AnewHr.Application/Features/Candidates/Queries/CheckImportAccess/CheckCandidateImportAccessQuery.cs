using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.Candidates.Queries.CheckImportAccess;

/// <summary>
/// Whether the caller may import candidates, asked before the request body is read (spec 0022, Clarify, Who imports;
/// AC-8; plan 0022, A-10): the secured pipeline answers it exactly as it answers the import itself — the same session
/// checks, the same HR roles, the same refusals — so nobody else makes the server read a file. The import command is
/// still checked itself: the pipeline stays the authority.
/// </summary>
public sealed record CheckCandidateImportAccessQuery : IRequest<bool>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => nameof(CheckCandidateImportAccessQuery);
}

public sealed class CheckCandidateImportAccessQueryHandler : IRequestHandler<CheckCandidateImportAccessQuery, bool>
{
    public Task<bool> Handle(CheckCandidateImportAccessQuery request, CancellationToken cancellationToken) => Task.FromResult(true);
}
