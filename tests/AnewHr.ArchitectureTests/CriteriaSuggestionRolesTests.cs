using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Criteria;
using AnewHr.Application.Features.Criteria.Suggestions;
using AnewHr.Application.Features.Positions;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0014, AC-8 (the pattern of <see cref="CriteriaRolesTests"/>): asking for, reading and deciding suggestions declare
/// exactly the HR roles — no Hiring Manager, no Administrator, no Employee, no superuser. Every handler reaches positions
/// and the engine only through <see cref="CriteriaSuggestionManagement"/>, which finds positions through
/// <see cref="PositionManagement"/> (the row rule) and changes criteria through <see cref="CriteriaManagement"/>.
/// </summary>
public sealed class CriteriaSuggestionRolesTests
{
    private const string SuggestionsFeature = "AnewHr.Application.Features.Criteria.Suggestions";

    private static readonly string[] Hr = [Roles.HrSpecialist, Roles.HrManager];

    public static bool IsSuggestionType(Type type) =>
        type.Namespace is { } ns && (ns == SuggestionsFeature || ns.StartsWith(SuggestionsFeature + ".", StringComparison.Ordinal));

    private static IReadOnlyList<Type> SuggestionTypes() =>
        [.. ApplicationAssembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && IsSuggestionType(t))];

    private static IReadOnlyList<Type> SuggestionRequests() => [.. SuggestionTypes().Where(t => typeof(IBaseRequest).IsAssignableFrom(t))];

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];

    [Fact]
    public void S0014_AC8_the_scan_sees_every_suggestion_request()
    {
        SuggestionRequests().Select(t => t.Name).ShouldBe(
            ["SuggestCriteriaCommand", "AcceptSuggestionCommand", "DismissSuggestionCommand", "GetCriteriaSuggestionsQuery"],
            ignoreOrder: true);
    }

    [Fact]
    public void S0014_AC8_every_suggestion_request_declares_exactly_the_HR_roles()
    {
        foreach (Type request in SuggestionRequests())
        {
            string[] roles = (RuntimeHelpers.GetUninitializedObject(request) as ISecuredRequest).ShouldNotBeNull($"{request.Name} is never anonymous").Roles;
            roles.Order().ShouldBe(Hr.Order(), request.Name);
            roles.ShouldNotContain(Roles.HiringManager, request.Name);
            roles.ShouldNotContain(Roles.Admin, request.Name);
        }
    }

    [Fact]
    public void S0014_AC8_every_suggestion_handler_reaches_positions_and_the_engine_only_through_the_shared_management()
    {
        Type[] handlers = [.. SuggestionTypes().Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal))];

        handlers.Length.ShouldBe(4);
        handlers.ShouldAllBe(h => Dependencies(h).SequenceEqual(new[] { typeof(CriteriaSuggestionManagement) }));
        Type[] management = Dependencies(typeof(CriteriaSuggestionManagement));
        management.ShouldContain(typeof(PositionManagement));
        management.ShouldContain(typeof(CriteriaManagement));
        management.ShouldContain(typeof(IEngineGateway));
        management.ShouldNotContain(typeof(IPositionRepository));
    }
}
