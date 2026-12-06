using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.CandidateCvs.Queries.CheckCvUploadAccess;

/// <summary>
/// Whether the caller may upload or replace a CV, asked before the request body is read (spec 0015, fix round 1, review
/// L-3): the secured pipeline answers it exactly as it answers the upload itself — the same session checks, the same HR
/// roles, the same refusals — so nobody else makes the server read a 5 MB form. The upload and replace commands are
/// still checked themselves: the pipeline stays the authority.
/// </summary>
public sealed record CheckCvUploadAccessQuery : IRequest<bool>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager];

    public override string ToString() => nameof(CheckCvUploadAccessQuery);
}

public sealed class CheckCvUploadAccessQueryHandler : IRequestHandler<CheckCvUploadAccessQuery, bool>
{
    public Task<bool> Handle(CheckCvUploadAccessQuery request, CancellationToken cancellationToken) => Task.FromResult(true);
}
