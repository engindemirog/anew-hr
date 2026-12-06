using System.Reflection;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Application.Features.Pipeline.Commands.ExportPositionApplications;
using AnewHr.Application.Features.Positions.Rules;
using AnewHr.Domain.Audit;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0021, AC-5 and AC-6 (S1, S2, S5, S6): the export is for HR only, reads the position through the row rule and
/// the board through the pipeline's masked read, never loads a candidate, never reaches the engine, a match, a kit or
/// the pipeline's write path, changes no application, and is the one caller of the audit log's export overload.
/// </summary>
public sealed class PipelineExportRolesTests
{
    private const string ExportFeature = "AnewHr.Application.Features.Pipeline.Commands.ExportPositionApplications";

    /// <summary>What the export must never depend on: identity data, engine output, decisions and the write path.</summary>
    private static readonly Type[] Forbidden =
    [
        typeof(ICandidateRepository), typeof(IEngineGateway), typeof(PipelineDecisions), typeof(IMatchAssessmentRepository),
        typeof(IInterviewKitRepository),
    ];

    private static Type[] Dependencies(Type type) =>
        [.. type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];

    [Fact]
    public void AC6_the_export_declares_exactly_the_HR_roles()
    {
        var command = new ExportPositionApplicationsCommand(Guid.Empty, "Comma");

        command.Roles.Order().ShouldBe(new[] { Roles.HrSpecialist, Roles.HrManager }.Order());
        command.Roles.ShouldNotContain(Roles.HiringManager);
        command.Roles.ShouldNotContain(Roles.Admin);
        command.Roles.ShouldNotContain(Roles.Employee);
    }

    [Fact]
    public void AC6_the_export_reads_through_the_row_rule_and_the_boards_masked_read_and_never_loads_a_candidate()
    {
        Type[] dependencies = Dependencies(typeof(ExportPositionApplicationsCommandHandler));

        dependencies.ShouldContain(typeof(PositionVisibility));
        dependencies.ShouldContain(typeof(IPipelineRepository));
        dependencies.ShouldContain(typeof(IAuditLog));
        foreach (Type forbidden in Forbidden)
        {
            dependencies.ShouldNotContain(forbidden);
        }
    }

    [Fact]
    public void AC2_no_type_of_the_export_reaches_identity_data_the_engine_a_match_a_kit_or_the_write_path()
    {
        Architecture.Types.Count(t => t.FullName.StartsWith(ExportFeature, StringComparison.Ordinal)).ShouldBeGreaterThan(2, "the scan sees the feature");
        Architecture.Types
            .Where(t => t.FullName.StartsWith(ExportFeature, StringComparison.Ordinal))
            .SelectMany(t => t.Dependencies.Select(d => d.Target.FullName))
            .Where(target => Forbidden.Any(f => f.FullName == target))
            .ShouldBeEmpty();
    }

    [Fact]
    public void AC5_the_export_changes_no_application_and_is_the_one_caller_of_the_export_overload()
    {
        NoSilentStageChangeTests.StageChangers(ExportFeature).ShouldBeEmpty();
        NoSilentStageChangeTests.AppendCallers(typeof(AuditExportDetail)).ShouldBe([typeof(ExportPositionApplicationsCommandHandler).FullName!]);
        NoSilentStageChangeTests.AppendCallers(typeof(AuditRationale)).ShouldNotContain(n => n.StartsWith(ExportFeature, StringComparison.Ordinal));
        NoSilentStageChangeTests.AppendCallers(typeof(AuditEngineDetail)).ShouldNotContain(n => n.StartsWith(ExportFeature, StringComparison.Ordinal));
    }

    /// <summary>The file's answer carries no bytes into a log line: its text form names the file and the counts only.</summary>
    [Fact]
    public void AC2_the_answer_and_the_command_print_no_content()
    {
        var file = new ExportedFile([0xEF, 0xBB, 0xBF, (byte)'X'], "POZ-2026-001_2026-12-06.csv", 1, 0);

        file.ToString().ShouldBe("ExportedFile { FileName = POZ-2026-001_2026-12-06.csv, RowsWritten = 1, RowsLeftOut = 0 }");
        typeof(ExportPositionApplicationsCommand).GetMethod(nameof(ToString), Type.EmptyTypes)!.DeclaringType.ShouldBe(typeof(ExportPositionApplicationsCommand));
    }
}
