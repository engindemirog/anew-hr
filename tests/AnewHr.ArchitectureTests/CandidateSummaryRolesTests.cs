using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.CandidateSummaries;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.Positions.Rules;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0019, AC-5 (the pattern of <see cref="InterviewKitRolesTests"/>): the summary's one request is a read declaring
/// exactly the HR roles and the Hiring Manager — no Administrator, no Employee, no superuser. Its handler reaches the summary
/// only through <see cref="CandidateSummaryReading"/>, which finds the application through <see cref="PositionVisibility"/>
/// and <see cref="IMatchSubjectReader"/>, reads the card through spec 0016's reading and the kit through spec 0018's
/// repository (plan amendments A-1, A-2), and holds nothing else.
/// </summary>
public sealed class CandidateSummaryRolesTests
{
    private const string SummaryFeature = "AnewHr.Application.Features.CandidateSummaries";

    private static IReadOnlyList<Type> SummaryTypes() =>
        [.. ApplicationAssembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace is { } ns && (ns == SummaryFeature || ns.StartsWith(SummaryFeature + ".", StringComparison.Ordinal)))];

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];

    [Fact]
    public void AC5_the_summary_has_one_request_a_read_for_HR_and_the_Hiring_Manager()
    {
        Type[] requests = [.. SummaryTypes().Where(t => typeof(IBaseRequest).IsAssignableFrom(t))];

        requests.Select(t => t.Name).ShouldBe(["GetCandidateSummaryQuery"]);
        string[] roles = (RuntimeHelpers.GetUninitializedObject(requests[0]) as ISecuredRequest).ShouldNotBeNull("never anonymous").Roles;
        roles.Order().ShouldBe(new[] { Roles.HrSpecialist, Roles.HrManager, Roles.HiringManager }.Order());
        roles.ShouldNotContain(Roles.Admin);
        roles.ShouldNotContain(Roles.Employee);
    }

    [Fact]
    public void AC5_the_handler_reaches_the_summary_only_through_its_reading_and_the_reading_through_the_row_rule()
    {
        Type[] handlers = [.. SummaryTypes().Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal))];

        handlers.Length.ShouldBe(1);
        Dependencies(handlers[0]).ShouldBe([typeof(CandidateSummaryReading)]);
        Dependencies(typeof(CandidateSummaryReading)).ShouldBe(
            [typeof(PositionVisibility), typeof(IMatchSubjectReader), typeof(MatchAssessmentReading), typeof(IInterviewKitRepository), typeof(IStaffDirectory), typeof(TimeProvider)]);
    }
}
