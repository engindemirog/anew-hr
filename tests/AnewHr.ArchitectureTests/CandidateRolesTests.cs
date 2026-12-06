using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Applications.Queries.ListPositionApplications;
using AnewHr.Application.Features.Positions.Rules;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0010, AC-7 and AC-8 (the pattern of <see cref="PositionRolesTests"/>): every candidate request declares
/// exactly the HR roles; a position's applications are for HR and Hiring Managers, read through
/// <see cref="PositionVisibility"/>. No Administrator, no Employee, no superuser.
/// </summary>
public sealed class CandidateRolesTests
{
    private const string CandidatesFeature = "AnewHr.Application.Features.Candidates";

    private static readonly string[] Hr = [Roles.HrSpecialist, Roles.HrManager];

    private static IReadOnlyList<Type> CandidateRequests() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(CandidatesFeature, StringComparison.Ordinal) == true)
            .Where(t => typeof(IBaseRequest).IsAssignableFrom(t))
            .ToList();

    private static string[]? RolesOf(Type request) =>
        RuntimeHelpers.GetUninitializedObject(request) is ISecuredRequest secured ? secured.Roles : null;

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];

    [Fact]
    public void The_scan_sees_every_candidate_request()
    {
        CandidateRequests().Select(t => t.Name).ShouldBe(
            // Spec 0022 (plan A-11): the import and its pre-body access check are candidate requests too.
            ["RecordCandidateCommand", "RecordConsentCommand", "AddApplicationCommand", "ListCandidatesQuery", "GetCandidateQuery", "ImportCandidatesCommand", "CheckCandidateImportAccessQuery"],
            ignoreOrder: true);
    }

    [Fact]
    public void Every_candidate_request_declares_exactly_the_HR_roles()
    {
        foreach (Type request in CandidateRequests())
        {
            string[] roles = RolesOf(request).ShouldNotBeNull($"{request.Name} is never anonymous");
            roles.Order().ShouldBe(Hr.Order(), request.Name);
            roles.ShouldNotContain(Roles.HiringManager, request.Name);
            roles.ShouldNotContain(Roles.Admin, request.Name);
            roles.ShouldNotContain(Roles.Employee, request.Name);
        }
    }

    [Fact]
    public void A_positions_applications_are_for_HR_and_hiring_managers_only()
    {
        RolesOf(typeof(ListPositionApplicationsQuery)).ShouldNotBeNull().Order()
            .ShouldBe(new[] { Roles.HrSpecialist, Roles.HrManager, Roles.HiringManager }.Order());
    }

    [Fact]
    public void A_positions_applications_are_read_through_the_row_rule_and_never_load_a_candidate()
    {
        Type[] dependencies = Dependencies(typeof(ListPositionApplicationsQueryHandler));

        dependencies.ShouldBe([typeof(PositionVisibility), typeof(IPositionRepository), typeof(IApplicationRepository)], ignoreOrder: true);
        dependencies.ShouldNotContain(typeof(ICandidateRepository));
    }
}
