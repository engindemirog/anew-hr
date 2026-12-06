using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Queries.GetApplication;
using AnewHr.Application.Features.Pipeline.Queries.GetPositionPipeline;
using AnewHr.Application.Features.Positions.Rules;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0011, AC-7 (S5; the pattern of <see cref="CandidateRolesTests"/>): moves, archives and restores declare
/// exactly the HR roles; the pipeline and the application are for HR and Hiring Managers, read through
/// <see cref="PositionVisibility"/>, and so is the write path. No Administrator, no Employee, no superuser.
/// </summary>
public sealed class PipelineRolesTests
{
    private const string PipelineFeature = "AnewHr.Application.Features.Pipeline";

    private static readonly string[] Hr = [Roles.HrSpecialist, Roles.HrManager];

    private static IReadOnlyList<Type> PipelineRequests() =>
        ApplicationAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.StartsWith(PipelineFeature, StringComparison.Ordinal) == true)
            .Where(t => typeof(IBaseRequest).IsAssignableFrom(t))
            .ToList();

    private static string[]? RolesOf(Type request) =>
        RuntimeHelpers.GetUninitializedObject(request) is ISecuredRequest secured ? secured.Roles : null;

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];

    // Plan 0021, A-6: the export is a pipeline command too, so the HR-only rule below covers it.
    [Fact]
    public void The_scan_sees_every_pipeline_request()
    {
        PipelineRequests().Select(t => t.Name).ShouldBe(
            ["MoveApplicationCommand", "MoveApplicationsCommand", "ArchiveApplicationCommand", "RestoreApplicationCommand", "GetPositionPipelineQuery", "GetApplicationQuery", "ExportPositionApplicationsCommand"],
            ignoreOrder: true);
    }

    [Fact]
    public void Every_decision_declares_exactly_the_HR_roles()
    {
        foreach (Type request in PipelineRequests().Where(t => t.Name.EndsWith("Command", StringComparison.Ordinal)))
        {
            string[] roles = RolesOf(request).ShouldNotBeNull($"{request.Name} is never anonymous");
            roles.Order().ShouldBe(Hr.Order(), request.Name);
        }
    }

    [Fact]
    public void The_pipeline_and_the_application_are_for_HR_and_hiring_managers_only()
    {
        foreach (Type query in new[] { typeof(GetPositionPipelineQuery), typeof(GetApplicationQuery) })
        {
            RolesOf(query).ShouldNotBeNull().Order().ShouldBe(new[] { Roles.HrSpecialist, Roles.HrManager, Roles.HiringManager }.Order(), query.Name);
        }

        foreach (Type request in PipelineRequests())
        {
            RolesOf(request).ShouldNotBeNull().ShouldNotContain(Roles.Admin, request.Name);
            RolesOf(request).ShouldNotBeNull().ShouldNotContain(Roles.Employee, request.Name);
        }
    }

    [Fact]
    public void Both_queries_and_the_write_path_read_through_the_row_rule_and_never_load_a_candidate()
    {
        foreach (Type type in new[] { typeof(GetPositionPipelineQueryHandler), typeof(GetApplicationQueryHandler), typeof(PipelineDecisions) })
        {
            Type[] dependencies = Dependencies(type);
            dependencies.ShouldContain(typeof(PositionVisibility), type.Name);
            dependencies.ShouldNotContain(typeof(ICandidateRepository), type.Name);
        }

        Dependencies(typeof(ApplicationViews)).ShouldNotContain(typeof(ICandidateRepository));
    }
}
