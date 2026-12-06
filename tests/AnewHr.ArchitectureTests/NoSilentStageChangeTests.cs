using System.Reflection;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.EngineProviders;
using AnewHr.Application.Features.MatchAssessments;
using AnewHr.Application.Features.MatchAssessments.Queries.CompareApplications;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.ArchiveApplication;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplication;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplications;
using AnewHr.Application.Features.Pipeline.Commands.RestoreApplication;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using ArchUnitNET.Domain.Dependencies;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0011, AC-5 (BR-01, S1, S6): no code changes an application's stage or archive state outside the pipeline's
/// one write path. Only the three decision handlers call <see cref="JobApplication.Move"/>, <c>Archive</c> or
/// <c>Restore</c>, each only through <see cref="PipelineDecisions"/>, and only <see cref="PipelineDecisions"/>
/// appends a decision to the audit log. A planted type proves the scan finds a silent change.
/// <para>Amended by plan 0013 (Amendments, A-1): the audit log also records engine calls and engine provider set-up
/// changes, through a second <c>Append</c> overload that takes engine details instead of a rationale. The rule keeps
/// what it guarded: the decision overload is still called by <see cref="PipelineDecisions"/> alone; the engine overload
/// only by the engine gateway and the set-up's management; no other Application type touches the port.</para>
/// </summary>
public sealed class NoSilentStageChangeTests
{
    private static readonly string[] StateChanges = [nameof(JobApplication.Move), nameof(JobApplication.Archive), nameof(JobApplication.Restore)];

    /// <summary>
    /// Every loaded type outside the domain that calls a state change of <see cref="JobApplication"/>, by its
    /// outermost type (a lambda's closure counts for the type that wrote it). MethodCallDependency targets, not
    /// MethodMembers(): the check must see calls between loaded assemblies (Known traps, spec 0002).
    /// </summary>
    internal static IReadOnlyList<string> StageChangers(string? inNamespace = null) =>
        [.. Architecture.Types
            .Where(t => !t.Assembly.FullName.StartsWith("AnewHr.Domain", StringComparison.Ordinal))
            .Where(t => inNamespace is null || t.FullName.StartsWith(inNamespace, StringComparison.Ordinal))
            .Where(t => t.Dependencies.OfType<MethodCallDependency>().Any(d =>
                d.TargetMember.DeclaringType.FullName == typeof(JobApplication).FullName && StateChanges.Contains(d.TargetMember.Name.Split('(')[0])))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .Order()];

    [Fact]
    public void Only_the_four_decision_handlers_change_an_applications_stage_or_archive_state()
    {
        // Spec 0020: the bulk move's handler is the fourth (0011 had three); it moves only inside the lambda it hands to the write path.
        StageChangers().Where(t => !t.StartsWith("AnewHr.ArchitectureTests", StringComparison.Ordinal)).ShouldBe(
            new[] { typeof(MoveApplicationCommandHandler), typeof(MoveApplicationsCommandHandler), typeof(ArchiveApplicationCommandHandler), typeof(RestoreApplicationCommandHandler) }.Select(t => t.FullName!).Order(),
            ignoreOrder: true);
    }

    [Fact]
    public void Each_decision_handler_reaches_the_application_only_through_the_write_path()
    {
        foreach (Type handler in new[] { typeof(MoveApplicationCommandHandler), typeof(MoveApplicationsCommandHandler), typeof(ArchiveApplicationCommandHandler), typeof(RestoreApplicationCommandHandler) })
        {
            handler.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType).ShouldBe([typeof(PipelineDecisions)], handler.Name);
        }
    }

    /// <summary>The outermost Application types that call the port's <c>Append</c> overload whose second parameter is <paramref name="second"/>.</summary>
    internal static IReadOnlyList<string> AppendCallers(Type second, string inAssembly = "AnewHr.Application") =>
        [.. Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith(inAssembly, StringComparison.Ordinal))
            .Where(t => t.Dependencies.OfType<MethodCallDependency>().Any(d =>
                d.TargetMember.DeclaringType.FullName == typeof(IAuditLog).FullName
                && d.TargetMember.Name == $"{nameof(IAuditLog.Append)}({typeof(AuditLogEntry).FullName},{second.FullName})"))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .Order()];

    [Fact]
    public void Only_the_write_path_appends_to_the_audit_log_and_the_port_only_appends()
    {
        typeof(IAuditLog).GetMethods().Select(m => (m.Name, Parameters: string.Join(',', m.GetParameters().Select(p => p.ParameterType.Name)))).ShouldBe(
            [(nameof(IAuditLog.Append), "AuditLogEntry,AuditRationale"), (nameof(IAuditLog.Append), "AuditLogEntry,AuditEngineDetail")],
            ignoreOrder: true);

        // A decision on an application is appended by the pipeline's write path alone (spec 0011, unchanged).
        AppendCallers(typeof(AuditRationale)).ShouldBe([typeof(PipelineDecisions).FullName!]);

        // An engine call or set-up change by the gateway and the set-up's management alone (plan 0013, A-1).
        AppendCallers(typeof(AuditEngineDetail)).ShouldBe(
            new[] { typeof(EngineGateway), typeof(EngineProviderManagement) }.Select(t => t.FullName!).Order());

        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Application", StringComparison.Ordinal))
            .Where(t => t.FullName != typeof(IAuditLog).FullName && t.Dependencies.Any(d => d.Target.FullName == typeof(IAuditLog).FullName))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .ShouldBe(new[] { typeof(PipelineDecisions), typeof(EngineGateway), typeof(EngineProviderManagement) }.Select(t => t.FullName!), ignoreOrder: true);
    }

    [Fact]
    public void Self_test_the_append_scan_sees_a_planted_caller_of_each_overload()
    {
        AppendCallers(typeof(AuditRationale), "AnewHr.ArchitectureTests").ShouldBe(["AnewHr.ArchitectureTests.Planted.AuditWriters.PlantedDecisionWriter"]);
        AppendCallers(typeof(AuditEngineDetail), "AnewHr.ArchitectureTests").ShouldBe(["AnewHr.ArchitectureTests.Planted.AuditWriters.PlantedEngineWriter"]);
    }

    [Fact]
    public void Self_test_a_planted_silent_stage_change_is_found()
    {
        StageChangers("AnewHr.ArchitectureTests.Planted").ShouldBe(["AnewHr.ArchitectureTests.Planted.SilentStageChanges.SilentStageChanger"]);
    }
    /// <summary>Spec 0017, AC-1 and AC-6: what each type of the comparison depends on, by constructor and by any use.</summary>
    private static readonly Type[] ComparisonForbidden =
    [
        typeof(IEngineGateway), typeof(IAuditLog), typeof(PipelineDecisions), typeof(IUnitOfWork), typeof(IMatchAssessmentRepository), typeof(IPipelineRepository),
    ];

    internal static IReadOnlyList<string> ComparisonWrites(params Type[] types) =>
        [.. types.SelectMany(type => Architecture.Types
            .Where(t => t.FullName == type.FullName || t.FullName.StartsWith(type.FullName + "+", StringComparison.Ordinal))
            .SelectMany(t => t.Dependencies)
            .Select(d => d.Target.FullName)
            .Where(target => ComparisonForbidden.Any(f => f.FullName == target))
            .Select(target => $"{type.Name} -> {target.Split('.')[^1]}"))
            .Distinct()
            .Order()];

    [Fact]
    public void S0017_the_comparison_never_reaches_the_engine_the_audit_log_the_pipeline_s_write_path_or_a_unit_of_work()
    {
        ComparisonWrites(typeof(MatchComparison), typeof(CompareApplicationsQueryHandler), typeof(CompareApplicationsQuery)).ShouldBeEmpty();
        typeof(MatchComparison).GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
            .ShouldBe([typeof(PositionVisibility), typeof(IMatchSubjectReader), typeof(MatchAssessmentReading), typeof(TimeProvider)]);
    }

    [Fact]
    public void Self_test_a_planted_comparison_that_asks_the_engine_audits_and_decides_is_found()
    {
        ComparisonWrites(typeof(AnewHr.ArchitectureTests.Planted.Comparisons.PlantedComparisonWriter)).ShouldBe(
            ["PlantedComparisonWriter -> IAuditLog", "PlantedComparisonWriter -> IEngineGateway", "PlantedComparisonWriter -> PipelineDecisions"]);
    }
}
