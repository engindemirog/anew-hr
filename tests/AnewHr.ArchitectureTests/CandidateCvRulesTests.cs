using System.Reflection;
using System.Runtime.CompilerServices;
using AnewHr.Application.Common.Documents;
using AnewHr.Application.Common.Persistence;
using AnewHr.Application.Common.Security;
using AnewHr.Application.Features.CandidateCvs;
using AnewHr.Application.Features.Pipeline;
using AnewHr.Domain.Audit;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// Spec 0015 (AC-7, AC-9; S3, S4, S6): every CV request is for HR only; every request, answer and view of the CV feature
/// declares its own <c>ToString</c>, so no file, file name or text is printed by a log (Known traps: MVC logs action
/// arguments at Trace); the CV record only grows and holds no text; one write path stores, seals and records a CV (so a
/// later import, B-95, goes through the same checks); a Hiring Manager's application view carries the evidence state only.
/// </summary>
public sealed class CandidateCvRulesTests
{
    private const string CvFeature = "AnewHr.Application.Features.CandidateCvs";

    private static readonly string[] Hr = [Roles.HrSpecialist, Roles.HrManager];

    private static bool InFeature(Type t) => t.Namespace?.StartsWith(CvFeature, StringComparison.Ordinal) == true;

    private static IReadOnlyList<Type> CvRequests() =>
        [.. ApplicationAssembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && InFeature(t) && typeof(IBaseRequest).IsAssignableFrom(t))];

    private static IEnumerable<Type> CvCarriers() =>
        ApplicationAssembly.GetTypes().Where(InFeature)
            .Concat([typeof(CvSection), typeof(CvExtraction)])
            .Where(t => t.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null);

    [Fact]
    public void S0015_the_scan_sees_every_cv_request()
    {
        CvRequests().Select(t => t.Name).ShouldBe(
            ["UploadCvCommand", "ReplaceCvCommand", "RemoveCvCommand", "GetCvQuery", "GetCvOriginalQuery", "GetCvEvidenceTextQuery", "CheckCvUploadAccessQuery"],
            ignoreOrder: true);
    }

    [Fact]
    public void S0015_AC7_every_cv_request_declares_exactly_the_HR_roles()
    {
        foreach (Type request in CvRequests())
        {
            string[] roles = (RuntimeHelpers.GetUninitializedObject(request) as ISecuredRequest).ShouldNotBeNull($"{request.Name} is never anonymous").Roles;
            roles.Order().ShouldBe(Hr.Order(), request.Name);
        }
    }

    [Fact]
    public void S0015_AC9_the_scan_sees_every_cv_carrier_and_each_overrides_ToString()
    {
        CvCarriers().Select(t => t.Name).ShouldBe(
            [
                "UploadCvCommand", "ReplaceCvCommand", "RemoveCvCommand", "GetCvQuery", "GetCvOriginalQuery", "GetCvEvidenceTextQuery", "CheckCvUploadAccessQuery",
                "CvView", "CandidateCvView", "CvEvidenceTextView", "CvOriginal", "CvIdentity", "CvSection", "CvExtraction",
                "Prepared", "Stored", "StoredSection", "MaskedCvText",
            ],
            ignoreOrder: true);
        CriteriaSuggestionRedactionTests.Violations(CvCarriers()).ShouldBeEmpty("a record without its own ToString prints every member, and MVC logs it at Trace");
    }

    [Fact]
    public void S0015_AC9_the_cv_record_only_grows_and_holds_no_text()
    {
        typeof(ICandidateCvLog).GetMethods().Select(m => m.Name).ShouldBe([nameof(ICandidateCvLog.Append)]);
        PropertyInfo[] properties = typeof(CandidateCvRecord).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(CandidateCvRecord).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName && m.Name != nameof(ToString)).Select(m => m.Name).ShouldBeEmpty();
        properties.Where(p => p.PropertyType == typeof(string) || p.PropertyType == typeof(byte[])).Select(p => p.Name)
            .ShouldBeEmpty("neither the file, its name nor any text can enter the record");
    }

    [Fact]
    public void S0015_AC9_only_the_cv_log_the_context_and_its_configuration_touch_cv_records_in_persistence()
    {
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Persistence", StringComparison.Ordinal) && !t.Namespace.FullName.Contains(".Migrations", StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == typeof(CandidateCvRecord).FullName))
            .Select(t => t.FullName)
            .ShouldBe(
                ["AnewHr.Persistence.Repositories.CandidateCvLog", "AnewHr.Persistence.Contexts.AnewHrDbContext", "AnewHr.Persistence.Configurations.CandidateCvRecordConfiguration"],
                ignoreOrder: true);
    }

    /// <summary>The write ports of a CV: whoever takes one in its constructor can store, read or record a CV.</summary>
    private static readonly Type[] WritePorts = [typeof(ICandidateCvLog), typeof(ICvTextExtractor)];

    internal static string[] WritePathViolations(IEnumerable<Type> types, Type allowed) =>
    [
        .. types.Where(t => t != allowed && t.IsClass)
            .Where(t => t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .SelectMany(c => c.GetParameters()).Any(p => WritePorts.Contains(p.ParameterType)))
            .Select(t => t.FullName!).Order(),
    ];

    [Fact]
    public void S0015_one_write_path_reads_masks_seals_and_records_a_cv()
    {
        WritePathViolations(ApplicationAssembly.GetTypes(), typeof(CvAttachment)).ShouldBeEmpty("an upload and a later import go through CvAttachment's checks");
        WritePathViolations(WebApiAssembly.GetTypes(), typeof(CvAttachment)).ShouldBeEmpty();
    }

    [Fact]
    public void S0015_self_test_a_second_writer_is_reported()
    {
        WritePathViolations([typeof(CvAttachment), typeof(PlantedSecondWriter), typeof(PlantedReader)], typeof(CvAttachment))
            .ShouldBe([typeof(PlantedSecondWriter).FullName!]);
    }

    public sealed class PlantedSecondWriter(ICandidateCvLog log)
    {
        public ICandidateCvLog Log { get; } = log;
    }

    public sealed class PlantedReader(ICvSealer sealer)
    {
        public ICvSealer Sealer { get; } = sealer;
    }

    [Fact]
    public void S0015_AC7_the_application_view_carries_the_evidence_state_and_date_only()
    {
        PropertyInfo[] evidence = [.. typeof(ApplicationView).GetProperties().Where(p => p.Name.StartsWith("Evidence", StringComparison.Ordinal) || p.Name.Contains("Cv", StringComparison.Ordinal))];

        evidence.Select(p => (p.Name, p.PropertyType)).ShouldBe([("Evidence", typeof(CvEvidenceState)), ("EvidenceUploadedAt", typeof(DateTimeOffset?))], ignoreOrder: true);
        MaskedViewTests.PersonalDataMembers(typeof(ApplicationView)).ShouldHaveSingleItem().ShouldEndWith(".ActorName");
    }
}
