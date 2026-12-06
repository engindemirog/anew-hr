using System.Reflection;
using AnewHr.Application.Common.Engine;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.Candidates.Commands.ImportCandidates;
using AnewHr.Application.Features.Candidates.Import;
using AnewHr.Application.Features.Candidates.Queries.CheckImportAccess;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using NArchitecture.Core.Application.Pipelines.Authorization;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0022, AC-7 and AC-8 (S1, S3, S5, S6): the import and its pre-body access check are for HR only; the handler is the
/// one caller of the audit log's import overload, reaches no engine, match, kit or pipeline write path; the reader and the
/// row rules are pure — no persistence, no file system, no network, no clock — so the file is read as data only. A planted
/// impure reader proves the purity scan.
/// </summary>
public sealed class CandidateImportRolesTests
{
    private const string ImportFeature = "AnewHr.Application.Features.Candidates.Commands.ImportCandidates";

    private const string ImportReading = "AnewHr.Application.Features.Candidates.Import";

    /// <summary>What the handler must never depend on: engine output, decisions and the pipeline's write path.</summary>
    private static readonly Type[] Forbidden =
    [
        typeof(IEngineGateway), typeof(PipelineDecisions), typeof(IPipelineRepository), typeof(IMatchAssessmentRepository), typeof(IInterviewKitRepository),
    ];

    /// <summary>Namespaces a pure reader never touches: the product's ports, the file system, the network, a clock or the environment.</summary>
    private static readonly string[] Impure =
    [
        "AnewHr.Application.Common.Persistence", "System.IO.File", "System.IO.Directory", "System.IO.FileStream", "System.Net", "System.TimeProvider",
        "System.DateTime", "System.DateTimeOffset", "System.Environment", "System.Diagnostics.Process", "System.Text.RegularExpressions",
    ];

    internal static IReadOnlyList<string> ImpureReaches(string inNamespace) =>
        [.. Architecture.Types
            .Where(t => t.FullName.StartsWith(inNamespace, StringComparison.Ordinal))
            .SelectMany(t => t.Dependencies.Select(d => d.Target.FullName)
                .Where(target => Impure.Any(i => target.StartsWith(i, StringComparison.Ordinal)))
                .Select(target => $"{t.FullName.Split('+')[0].Split('.')[^1]} -> {target}"))
            .Distinct()
            .Order()];

    [Fact]
    public void AC8_the_import_and_its_access_check_declare_exactly_the_HR_roles()
    {
        foreach (ISecuredRequest request in new ISecuredRequest[] { new ImportCandidatesCommand(Guid.Empty, true, ReadOnlyMemory<byte>.Empty), new CheckCandidateImportAccessQuery() })
        {
            request.Roles.Order().ShouldBe(new[] { Roles.HrSpecialist, Roles.HrManager }.Order(), request.GetType().Name);
            request.Roles.ShouldNotContain(Roles.HiringManager);
            request.Roles.ShouldNotContain(Roles.Admin);
            request.Roles.ShouldNotContain(Roles.Employee);
        }
    }

    [Fact]
    public void AC7_the_handler_reaches_no_engine_match_kit_or_pipeline_write_path_and_is_the_one_caller_of_the_import_overload()
    {
        Type[] dependencies = [.. typeof(ImportCandidatesCommandHandler).GetConstructors(BindingFlags.Public | BindingFlags.Instance).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)];
        dependencies.ShouldContain(typeof(IAuditLog));
        dependencies.ShouldContain(typeof(ICandidateNumberAllocator));
        Architecture.Types.Count(t => t.FullName.StartsWith(ImportFeature, StringComparison.Ordinal)).ShouldBeGreaterThan(2, "the scan sees the feature");
        Architecture.Types
            .Where(t => t.FullName.StartsWith(ImportFeature, StringComparison.Ordinal) || t.FullName.StartsWith(ImportReading, StringComparison.Ordinal))
            .SelectMany(t => t.Dependencies.Select(d => d.Target.FullName))
            .Where(target => Forbidden.Any(f => f.FullName == target))
            .ShouldBeEmpty();
        NoSilentStageChangeTests.AppendCallers(typeof(AuditImportDetail)).ShouldBe([typeof(ImportCandidatesCommandHandler).FullName!]);
    }

    [Fact]
    public void AC4_the_reader_and_the_row_rules_are_pure_and_take_bytes_and_today_only()
    {
        Architecture.Types.Count(t => t.FullName.StartsWith(ImportReading, StringComparison.Ordinal)).ShouldBeGreaterThan(5, "the scan sees the reading");
        ImpureReaches(ImportReading).ShouldBeEmpty();
        typeof(CandidateCsvReader).GetMethod(nameof(CandidateCsvReader.Read))!.GetParameters().Select(p => p.ParameterType).ShouldBe([typeof(ReadOnlySpan<byte>)]);
        typeof(CandidateImportRows).GetMethod(nameof(CandidateImportRows.Check))!.GetParameters().Select(p => p.ParameterType).ShouldBe([typeof(IReadOnlyList<CsvRow>), typeof(DateOnly)]);
    }

    [Fact]
    public void Self_test_a_planted_impure_reader_is_found()
    {
        ImpureReaches("AnewHr.ArchitectureTests.Planted.ImportReaders").ShouldBe(
        [
            "PlantedImpureReader -> AnewHr.Application.Common.Persistence.ICandidateRepository",
            "PlantedImpureReader -> System.IO.File",
            "PlantedImpureReader -> System.TimeProvider",
        ]);
    }

    /// <summary>The command, its answer and the read result carry no file content into a log line.</summary>
    [Fact]
    public void AC5_requests_and_results_print_no_content()
    {
        foreach (Type type in new[] { typeof(ImportCandidatesCommand), typeof(CsvRow), typeof(CsvReadResult), typeof(ImportCandidateRow) })
        {
            type.GetMethod(nameof(ToString), Type.EmptyTypes)!.DeclaringType.ShouldBe(type, type.Name);
        }

        typeof(ImportRefusal).GetProperties().ShouldNotContain(p => p.PropertyType == typeof(string));
    }
}
