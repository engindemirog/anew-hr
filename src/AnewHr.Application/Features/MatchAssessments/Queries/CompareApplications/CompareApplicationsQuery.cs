using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace AnewHr.Application.Features.MatchAssessments.Queries.CompareApplications;

/// <summary>
/// Two to four applications of one position side by side (spec 0017): HR on every position, the Hiring Manager on the
/// positions naming them. Administrators and Employees are refused before any lookup (roles, then validation, then the
/// row rule).
/// </summary>
public sealed record CompareApplicationsQuery(Guid PositionId, IReadOnlyList<Guid> ApplicationIds) : IRequest<ComparisonView>, ISecuredRequest
{
    public string[] Roles => [Common.Security.Roles.HrSpecialist, Common.Security.Roles.HrManager, Common.Security.Roles.HiringManager];

    public override string ToString() => $"{nameof(CompareApplicationsQuery)} {{ PositionId = {PositionId}, ApplicationIds = {ApplicationIds?.Count ?? 0} }}";
}

/// <summary>Two to four applications, none named twice (Requirement 1; codes only, no values).</summary>
public sealed class CompareApplicationsQueryValidator : AbstractValidator<CompareApplicationsQuery>
{
    public const int Fewest = 2;
    public const int Most = 4;
    public const string Count = "comparison.count";
    public const string Duplicate = "comparison.duplicate";

    public CompareApplicationsQueryValidator()
    {
        RuleFor(q => q.ApplicationIds).Cascade(CascadeMode.Stop)
            .Must(ids => ids is { Count: >= Fewest and <= Most }).WithMessage(Count)
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage(Duplicate);
    }
}

public sealed class CompareApplicationsQueryHandler(MatchComparison comparison) : IRequestHandler<CompareApplicationsQuery, ComparisonView>
{
    public Task<ComparisonView> Handle(CompareApplicationsQuery request, CancellationToken cancellationToken) =>
        comparison.CompareAsync(request.PositionId, request.ApplicationIds, cancellationToken);
}
