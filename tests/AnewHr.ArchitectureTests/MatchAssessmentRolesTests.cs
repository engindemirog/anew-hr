using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0016, AC-7 (the pattern of <see cref="CriteriaSuggestionRolesTests"/>): assessing and recording a human verdict
/// declare exactly the HR roles; reading adds the Hiring Manager — no Administrator, no Employee, no superuser. Each
/// handler reaches the matrix only through its one service, and each service finds the application through
/// <see cref="PositionVisibility"/> (the row rule of spec 0008) and <see cref="IMatchSubjectReader"/>.
/// <para>Spec 0017, AC-5 (plan A-11): the comparison query is a read — it declares the reading roles — and its service is
/// held to the same row rule.</para>
/// </summary>
public sealed class MatchAssessmentRolesTests
{
    private const string MatchFeature = "AnewHr.Application.Features.MatchAssessments";

    private static readonly string[] Hr = [Roles.HrSpecialist, Roles.HrManager];

    private static IReadOnlyList<Type> MatchTypes() =>
        [.. ApplicationAssembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace is { } ns && (ns == MatchFeature || ns.StartsWith(MatchFeature + ".", StringComparison.Ordinal)))];

    private static IReadOnlyList<Type> MatchRequests() => [.. MatchTypes().Where(t => typeof(IBaseRequest).IsAssignableFrom(t))];

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];

    private static string[] RolesOf(Type request) =>
        (RuntimeHelpers.GetUninitializedObject(request) as ISecuredRequest).ShouldNotBeNull($"{request.Name} is never anonymous").Roles;

    [Fact]
    public void AC7_the_scan_sees_every_match_request()
    {
        MatchRequests().Select(t => t.Name).ShouldBe(["AssessApplicationCommand", "RecordHumanVerdictCommand", "GetMatchAssessmentQuery", "CompareApplicationsQuery"], ignoreOrder: true);
    }

    [Fact]
    public void AC7_assessing_and_recording_declare_exactly_the_HR_roles_and_reading_adds_the_Hiring_Manager()
    {
        foreach (Type request in MatchRequests())
        {
            string[] roles = RolesOf(request);
            string[] expected = request.Name.EndsWith("Query", StringComparison.Ordinal) ? [.. Hr, Roles.HiringManager] : Hr;
            roles.Order().ShouldBe(expected.Order(), request.Name);
            roles.ShouldNotContain(Roles.Admin, request.Name);
            roles.ShouldNotContain(Roles.Employee, request.Name);
        }
    }

    [Fact]
    public void AC7_each_handler_reaches_the_matrix_only_through_its_service_and_each_service_through_the_row_rule()
    {
        Type[] handlers = [.. MatchTypes().Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal))];

        handlers.Length.ShouldBe(4);
        handlers.SelectMany(Dependencies).Distinct()
            .ShouldBe([typeof(MatchAssessmentRun), typeof(MatchAssessmentReading), typeof(MatchHumanVerdicts), typeof(MatchComparison)], ignoreOrder: true);
        foreach (Type service in new[] { typeof(MatchAssessmentRun), typeof(MatchAssessmentReading), typeof(MatchHumanVerdicts), typeof(MatchComparison) })
        {
            Type[] dependencies = Dependencies(service);
            dependencies.ShouldContain(typeof(PositionVisibility), service.Name);
            dependencies.ShouldContain(typeof(IMatchSubjectReader), service.Name);
            dependencies.ShouldNotContain(typeof(IPositionRepository), service.Name);
            dependencies.ShouldNotContain(typeof(IApplicationRepository), service.Name);
            dependencies.ShouldNotContain(typeof(ICandidateRepository), service.Name);
        }

        // Only the run calls the engine, and it reads the CV through Recruiting's published reader alone.
        Dependencies(typeof(MatchAssessmentRun)).ShouldContain(typeof(IEngineGateway));
        Dependencies(typeof(MatchAssessmentRun)).ShouldContain(typeof(IMaskedCvTextReader));
        Dependencies(typeof(MatchAssessmentReading)).ShouldNotContain(typeof(IEngineGateway));
        Dependencies(typeof(MatchHumanVerdicts)).ShouldNotContain(typeof(IEngineGateway));

        // Spec 0017: the comparison reads every column through the card's own reading, and never the gateway.
        Dependencies(typeof(MatchComparison)).ShouldContain(typeof(MatchAssessmentReading));
        Dependencies(typeof(MatchComparison)).ShouldNotContain(typeof(IEngineGateway));
        Dependencies(typeof(MatchComparison)).ShouldNotContain(typeof(IMatchAssessmentRepository));
    }
}
