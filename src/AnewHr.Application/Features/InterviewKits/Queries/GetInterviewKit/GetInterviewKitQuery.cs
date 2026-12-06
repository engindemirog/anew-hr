using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.InterviewKits.Queries.GetInterviewKit;

/// <summary>
/// The Interview kit card of an application (spec 0018, Requirement 7): HR, and the Hiring Manager its position names; any
/// other application is not found exactly as an unknown one.
/// </summary>
public sealed record GetInterviewKitQuery(Guid ApplicationId) : IRequest<InterviewKitView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];

    public override string ToString() => $"{nameof(GetInterviewKitQuery)} {{ ApplicationId = {ApplicationId} }}";
}

public sealed class GetInterviewKitQueryHandler(InterviewKitReading reading) : IRequestHandler<GetInterviewKitQuery, InterviewKitView>
{
    public Task<InterviewKitView> Handle(GetInterviewKitQuery request, CancellationToken cancellationToken) => reading.ViewAsync(request.ApplicationId, cancellationToken);
}
