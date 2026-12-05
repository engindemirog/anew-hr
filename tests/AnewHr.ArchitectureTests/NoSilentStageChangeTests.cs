using System.Reflection;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.ArchiveApplication;
using AnewHr.Application.Features.Pipeline.Commands.MoveApplication;
using AnewHr.Application.Features.Pipeline.Commands.RestoreApplication;
using AnewHr.Domain.Recruiting;
using ArchUnitNET.Domain.Dependencies;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0011, AC-5 (BR-01, S1, S6): no code changes an application's stage or archive state outside the pipeline's
/// one write path. Only the three decision handlers call <see cref="JobApplication.Move"/>, <c>Archive</c> or
/// <c>Restore</c>, each only through <see cref="PipelineDecisions"/>, and only <see cref="PipelineDecisions"/>
/// appends to the audit log. A planted type proves the scan finds a silent change.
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
    public void Only_the_three_decision_handlers_change_an_applications_stage_or_archive_state()
    {
        StageChangers().Where(t => !t.StartsWith("AnewHr.ArchitectureTests", StringComparison.Ordinal)).ShouldBe(
            new[] { typeof(MoveApplicationCommandHandler), typeof(ArchiveApplicationCommandHandler), typeof(RestoreApplicationCommandHandler) }.Select(t => t.FullName!).Order(),
            ignoreOrder: true);
    }

    [Fact]
    public void Each_decision_handler_reaches_the_application_only_through_the_write_path()
    {
        foreach (Type handler in new[] { typeof(MoveApplicationCommandHandler), typeof(ArchiveApplicationCommandHandler), typeof(RestoreApplicationCommandHandler) })
        {
            handler.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType).ShouldBe([typeof(PipelineDecisions)], handler.Name);
        }
    }

    [Fact]
    public void Only_the_write_path_appends_to_the_audit_log_and_the_port_only_appends()
    {
        typeof(IAuditLog).GetMethods().Select(m => m.Name).ShouldBe([nameof(IAuditLog.Append)]);
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Application", StringComparison.Ordinal))
            .Where(t => t.FullName != typeof(IAuditLog).FullName && t.Dependencies.Any(d => d.Target.FullName == typeof(IAuditLog).FullName))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .ShouldBe([typeof(PipelineDecisions).FullName!]);
    }

    [Fact]
    public void Self_test_a_planted_silent_stage_change_is_found()
    {
        StageChangers("AnewHr.ArchitectureTests.Planted").ShouldBe(["AnewHr.ArchitectureTests.Planted.SilentStageChanges.SilentStageChanger"]);
    }
}
