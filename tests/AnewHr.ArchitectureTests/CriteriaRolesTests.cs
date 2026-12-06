using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Criteria;
using AnewHr.Application.Features.Positions;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0009, AC-6 and AC-7 (the pattern of <see cref="PositionRolesTests"/>): each criteria change declares
/// exactly the HR roles. No Hiring Manager (they read criteria through the position's details), no
/// Administrator, no Employee, no superuser. Every criteria handler reaches positions only through
/// <see cref="CriteriaManagement"/> and <see cref="PositionManagement"/>, so the row rule always applies.
/// </summary>
public sealed class CriteriaRolesTests
{
    private const string CriteriaFeature = "AnewHr.Application.Features.Criteria";

    private static readonly string[] Hr = [Roles.HrSpecialist, Roles.HrManager];

    private static IReadOnlyList<Type> CriteriaTypes() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(CriteriaFeature, StringComparison.Ordinal) == true)
            .Where(t => !CriteriaSuggestionRolesTests.IsSuggestionType(t)) // spec 0014's requests: CriteriaSuggestionRolesTests
            .ToList();

    private static IReadOnlyList<Type> CriteriaRequests() => CriteriaTypes().Where(t => typeof(IBaseRequest).IsAssignableFrom(t)).ToList();

    private static string[]? RolesOf(Type request) =>
        RuntimeHelpers.GetUninitializedObject(request) is ISecuredRequest secured ? secured.Roles : null;

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];

    [Fact]
    public void The_scan_sees_every_criteria_request()
    {
        CriteriaRequests().Select(t => t.Name).ShouldBe(
            ["AddCriterionCommand", "EditCriterionCommand", "MoveCriterionCommand", "RemoveCriterionCommand"],
            ignoreOrder: true);
    }

    [Fact]
    public void Every_criteria_change_declares_exactly_the_HR_roles()
    {
        foreach (Type request in CriteriaRequests())
        {
            string[] roles = RolesOf(request).ShouldNotBeNull($"{request.Name} is never anonymous");
            roles.Order().ShouldBe(Hr.Order(), request.Name);
            roles.ShouldNotContain(Roles.HiringManager, request.Name);
            roles.ShouldNotContain(Roles.Admin, request.Name);
        }
    }

    [Fact]
    public void Every_criteria_handler_reaches_positions_only_through_the_shared_management_and_its_row_rule()
    {
        Type[] handlers = [.. CriteriaTypes().Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal))];

        handlers.Length.ShouldBe(4);
        handlers.ShouldAllBe(h => Dependencies(h).SequenceEqual(new[] { typeof(CriteriaManagement) }));
        Dependencies(typeof(CriteriaManagement)).ShouldContain(typeof(PositionManagement));
        Dependencies(typeof(CriteriaManagement)).ShouldNotContain(typeof(IPositionRepository));
        Dependencies(typeof(PositionManagement)).ShouldContain(typeof(Application.Features.Positions.Rules.PositionVisibility));
    }
}
