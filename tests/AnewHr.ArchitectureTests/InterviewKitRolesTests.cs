using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.InterviewKits;
using AnewHr.Application.Features.Positions.Rules;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0018, AC-8 (the pattern of <see cref="MatchAssessmentRolesTests"/>): asking the engine, deciding suggestions and
/// changing the kit declare exactly the HR roles; reading and recording a scorecard add the Hiring Manager — no
/// Administrator, no Employee, no superuser. Each handler reaches the kit only through its one service, and each service
/// finds the application through <see cref="PositionVisibility"/> and <see cref="IMatchSubjectReader"/>.
/// </summary>
public sealed class InterviewKitRolesTests
{
    private const string KitFeature = "AnewHr.Application.Features.InterviewKits";

    private static readonly string[] Hr = [Roles.HrSpecialist, Roles.HrManager];

    private static readonly string[] WithHiringManager = ["SubmitScorecardCommand", "GetInterviewKitQuery", "GetScorecardQuery"];

    private static IReadOnlyList<Type> KitTypes() =>
        [.. ApplicationAssembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace is { } ns && (ns == KitFeature || ns.StartsWith(KitFeature + ".", StringComparison.Ordinal)))];

    private static IReadOnlyList<Type> KitRequests() => [.. KitTypes().Where(t => typeof(IBaseRequest).IsAssignableFrom(t))];

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];

    private static string[] RolesOf(Type request) =>
        (RuntimeHelpers.GetUninitializedObject(request) as ISecuredRequest).ShouldNotBeNull($"{request.Name} is never anonymous").Roles;

    [Fact]
    public void AC8_the_scan_sees_every_kit_request()
    {
        KitRequests().Select(t => t.Name).ShouldBe(
            ["SuggestQuestionsCommand", "AcceptQuestionCommand", "DismissQuestionCommand", "AddKitQuestionCommand", "RemoveKitQuestionCommand", "SubmitScorecardCommand",
             "GetInterviewKitQuery", "GetScorecardQuery"],
            ignoreOrder: true);
    }

    [Fact]
    public void AC8_HR_actions_declare_exactly_the_HR_roles_and_reading_and_scorecards_add_the_Hiring_Manager()
    {
        foreach (Type request in KitRequests())
        {
            string[] roles = RolesOf(request);
            string[] expected = WithHiringManager.Contains(request.Name) ? [.. Hr, Roles.HiringManager] : Hr;
            roles.Order().ShouldBe(expected.Order(), request.Name);
            roles.ShouldNotContain(Roles.Admin, request.Name);
            roles.ShouldNotContain(Roles.Employee, request.Name);
        }
    }

    [Fact]
    public void AC8_each_handler_reaches_the_kit_only_through_its_service_and_each_service_through_the_row_rule()
    {
        Type[] services = [typeof(SuggestQuestionsFlow), typeof(InterviewKitEditing), typeof(InterviewScorecards), typeof(InterviewKitReading)];
        Type[] handlers = [.. KitTypes().Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal))];

        handlers.Length.ShouldBe(8);
        handlers.SelectMany(Dependencies).Distinct().ShouldBe(services, ignoreOrder: true);
        foreach (Type service in services)
        {
            Type[] dependencies = Dependencies(service);
            dependencies.ShouldContain(typeof(PositionVisibility), service.Name);
            dependencies.ShouldContain(typeof(IMatchSubjectReader), service.Name);
            dependencies.ShouldNotContain(typeof(IPositionRepository), service.Name);
            dependencies.ShouldNotContain(typeof(IApplicationRepository), service.Name);
            dependencies.ShouldNotContain(typeof(ICandidateRepository), service.Name);
        }

        // Only the flow calls the engine.
        Dependencies(typeof(SuggestQuestionsFlow)).ShouldContain(typeof(IEngineGateway));
        foreach (Type service in services.Skip(1))
        {
            Dependencies(service).ShouldNotContain(typeof(IEngineGateway), service.Name);
        }
    }
}
