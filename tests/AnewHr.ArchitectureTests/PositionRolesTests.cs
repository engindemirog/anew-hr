using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Positions;
using AnewHr.Application.Features.Positions.Rules;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0008, AC-7, AC-8 (the pattern of <see cref="UserManagementRolesTests"/>): each position request
/// declares exactly its roles. Changes are for HR Specialists and HR Managers only; the list and the
/// details also for Hiring Managers, whose row rule lives in <see cref="PositionVisibility"/>. No
/// Administrator, no Employee, no superuser.
/// </summary>
public sealed class PositionRolesTests
{
    private const string PositionsFeature = "AnewHr.Application.Features.Positions";

    private static readonly string[] Hr = [Roles.HrSpecialist, Roles.HrManager];
    private static readonly string[] HrAndHiringManager = [Roles.HrSpecialist, Roles.HrManager, Roles.HiringManager];
    private static readonly string[] ReadByHiringManagers = ["ListPositionsQuery", "GetPositionQuery"];

    private static IReadOnlyList<Type> PositionTypes() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(PositionsFeature, StringComparison.Ordinal) == true)
            .ToList();

    private static IReadOnlyList<Type> PositionRequests() => PositionTypes().Where(t => typeof(IBaseRequest).IsAssignableFrom(t)).ToList();

    private static string[]? RolesOf(Type request) =>
        RuntimeHelpers.GetUninitializedObject(request) is ISecuredRequest secured ? secured.Roles : null;

    [Fact]
    public void Every_position_change_and_the_picker_declare_exactly_the_HR_roles()
    {
        var declared = PositionRequests().Where(t => !ReadByHiringManagers.Contains(t.Name)).ToDictionary(t => t.Name, RolesOf);

        declared.ShouldNotBeEmpty();
        declared.Where(d => d.Value is null).Select(d => d.Key).ShouldBeEmpty("a position request is never anonymous");
        declared.Where(d => d.Value is null || !d.Value.Order().SequenceEqual(Hr.Order())).Select(d => d.Key)
            .ShouldBeEmpty("each declares exactly HrSpecialist and HrManager");
    }

    [Fact]
    public void The_list_and_the_details_declare_exactly_HR_and_the_hiring_manager()
    {
        foreach (Type query in PositionRequests().Where(t => ReadByHiringManagers.Contains(t.Name)))
        {
            RolesOf(query).ShouldNotBeNull(query.Name).Order().ShouldBe(HrAndHiringManager.Order(), query.Name);
        }
    }

    [Fact]
    public void The_scan_sees_every_position_request()
    {
        // Guards against a scan that silently finds fewer requests (a moved namespace, the wrong assembly).
        PositionRequests().Select(t => t.Name).ShouldBe(
            ["CreatePositionCommand", "EditPositionCommand", "OpenPositionCommand", "ClosePositionCommand", "ReopenPositionCommand", "GetPositionQuery", "ListPositionsQuery", "ListHiringManagersQuery"],
            ignoreOrder: true);
    }

    [Fact]
    public void Every_handler_that_reads_positions_goes_through_the_row_rule()
    {
        // Plan 0008, Risks: a later query must not forget the Hiring Manager rule. Only creation adds a position
        // without reading one; every other reader takes PositionVisibility, directly or through PositionManagement.
        Type[] readers = [.. PositionTypes().Where(t => Dependencies(t).Contains(typeof(IPositionRepository)) && t != typeof(PositionManagement))];

        readers.Select(t => t.Name).ShouldBe(["CreatePositionCommandHandler", "ListPositionsQueryHandler"], ignoreOrder: true);
        Dependencies(typeof(PositionManagement)).ShouldContain(typeof(PositionVisibility));
        Dependencies(readers.Single(t => t.Name == "ListPositionsQueryHandler")).ShouldContain(typeof(PositionVisibility));
        typeof(IPositionRepository).GetMethods().Where(m => m.Name is "FindAsync" or "ListAsync")
            .ShouldAllBe(m => m.GetParameters().Any(p => p.ParameterType == typeof(PositionScope)));
    }

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];
}
