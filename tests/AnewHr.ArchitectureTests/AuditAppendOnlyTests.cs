using System.Reflection;
using AnewHr.Application.Common.Persistence;
using AnewHr.Domain.Audit;
using Shouldly;
using static AnewHr.ArchitectureTests.ArchitectureRules;

namespace AnewHr.ArchitectureTests;

/// <summary>
/// S6 (spec 0005, AC-10): the record of changes only grows. The code offers no way to change or
/// remove an entry; the database trigger refuses it from anywhere else (integration tests).
/// </summary>
public sealed class AuditAppendOnlyTests
{
    private static readonly string[] AllowedInPersistence =
    [
        "AnewHr.Persistence.Repositories.UserChangeLog",
        "AnewHr.Persistence.Contexts.AnewHrDbContext",
        "AnewHr.Persistence.Configurations.UserChangeRecordConfiguration",
    ];

    [Fact]
    public void The_change_log_port_only_appends()
    {
        typeof(IUserChangeLog).GetMethods().Select(m => m.Name).ShouldBe([nameof(IUserChangeLog.Append)]);
    }

    [Fact]
    public void A_change_record_cannot_be_altered_once_made()
    {
        PropertyInfo[] properties = typeof(UserChangeRecord).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(UserChangeRecord).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
    }

    [Fact]
    public void Only_the_change_log_the_context_and_its_configuration_touch_change_records_in_persistence()
    {
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Persistence", StringComparison.Ordinal) && !t.Namespace.FullName.Contains(".Migrations", StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == typeof(UserChangeRecord).FullName))
            .Select(t => t.FullName)
            .ShouldBe(AllowedInPersistence, ignoreOrder: true);
    }

    // Spec 0008, AC-9: the record of position changes follows the same rules.
    private static readonly string[] AllowedInPersistenceForPositions =
    [
        "AnewHr.Persistence.Repositories.PositionChangeLog",
        "AnewHr.Persistence.Contexts.AnewHrDbContext",
        "AnewHr.Persistence.Configurations.PositionChangeRecordConfiguration",
    ];

    [Fact]
    public void The_position_change_log_port_only_appends()
    {
        typeof(IPositionChangeLog).GetMethods().Select(m => m.Name).ShouldBe([nameof(IPositionChangeLog.Append)]);
    }

    [Fact]
    public void A_position_change_record_cannot_be_altered_once_made_and_holds_no_free_text()
    {
        PropertyInfo[] properties = typeof(PositionChangeRecord).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(PositionChangeRecord).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).ShouldBeEmpty("no posting text can enter the record");
    }

    [Fact]
    public void Only_the_position_change_log_the_context_and_its_configuration_touch_position_change_records_in_persistence()
    {
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Persistence", StringComparison.Ordinal) && !t.Namespace.FullName.Contains(".Migrations", StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == typeof(PositionChangeRecord).FullName))
            .Select(t => t.FullName)
            .ShouldBe(AllowedInPersistenceForPositions, ignoreOrder: true);
    }

    // Spec 0009, AC-8: the record of criteria changes follows the same rules.
    private static readonly string[] AllowedInPersistenceForCriteria =
    [
        "AnewHr.Persistence.Repositories.CriterionChangeLog",
        "AnewHr.Persistence.Contexts.AnewHrDbContext",
        "AnewHr.Persistence.Configurations.CriterionChangeRecordConfiguration",
    ];

    [Fact]
    public void The_criterion_change_log_port_only_appends()
    {
        typeof(ICriterionChangeLog).GetMethods().Select(m => m.Name).ShouldBe([nameof(ICriterionChangeLog.Append)]);
    }

    [Fact]
    public void A_criterion_change_record_cannot_be_altered_once_made_and_holds_no_free_text()
    {
        PropertyInfo[] properties = typeof(CriterionChangeRecord).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(CriterionChangeRecord).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).ShouldBeEmpty("neither a criterion's text nor its note can enter the record");
    }

    [Fact]
    public void Only_the_criterion_change_log_the_context_and_its_configuration_touch_criterion_change_records_in_persistence()
    {
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Persistence", StringComparison.Ordinal) && !t.Namespace.FullName.Contains(".Migrations", StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == typeof(CriterionChangeRecord).FullName))
            .Select(t => t.FullName)
            .ShouldBe(AllowedInPersistenceForCriteria, ignoreOrder: true);
    }

    // Spec 0010, AC-9: the records of candidate and application changes follow the same rules, and hold no
    // personal data: no string member at all, so no name, contact data or free text can enter them, and no
    // date other than the record's own time, so no date the candidate gave.
    public static TheoryData<Type, Type, string> CandidateRecords => new()
    {
        { typeof(CandidateChangeRecord), typeof(ICandidateChangeLog), "AnewHr.Persistence.Repositories.CandidateChangeLog" },
        { typeof(ApplicationChangeRecord), typeof(IApplicationChangeLog), "AnewHr.Persistence.Repositories.ApplicationChangeLog" },
    };

    [Theory]
    [MemberData(nameof(CandidateRecords))]
    public void A_candidate_or_application_change_log_port_only_appends(Type record, Type port, string log)
    {
        _ = record;
        _ = log;
        port.GetMethods().Select(m => m.Name).ShouldBe(["Append"]);
    }

    [Theory]
    [MemberData(nameof(CandidateRecords))]
    public void A_candidate_or_application_change_record_cannot_be_altered_once_made_and_holds_no_personal_data(Type record, Type port, string log)
    {
        _ = port;
        _ = log;
        PropertyInfo[] properties = record.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        record.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).ShouldBeEmpty("no name, contact data or free text can enter the record");
        properties.Where(p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) is var t && (t == typeof(DateOnly) || t == typeof(DateTime) || (t == typeof(DateTimeOffset) && p.Name != "At")))
            .Select(p => p.Name).ShouldBeEmpty("no date the candidate gave enters the record");
    }

    [Theory]
    [MemberData(nameof(CandidateRecords))]
    public void Only_its_change_log_the_context_and_its_configuration_touch_a_candidate_or_application_record_in_persistence(Type record, Type port, string log)
    {
        _ = port;
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Persistence", StringComparison.Ordinal) && !t.Namespace.FullName.Contains(".Migrations", StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == record.FullName))
            .Select(t => t.FullName)
            .ShouldBe([log, "AnewHr.Persistence.Contexts.AnewHrDbContext", $"AnewHr.Persistence.Configurations.{record.Name}Configuration"], ignoreOrder: true);
    }

    // Spec 0011, AC-8 (BR-08): the audit log follows the same rules. An entry's only text is the candidate's
    // business id (checked to be one, in the domain and by the database) and its only date is its own time; the
    // rationale is the one free text, kept in its own row beside the entry.
    // Amended by plan 0013 (A-1): the port has a second Append overload, for engine entries; it still only appends.
    // Amended by plan 0021 (A-3): a third, for export entries; it still only appends.
    // Amended by plan 0022 (A-2): a fourth, for import entries; it still only appends.
    [Fact]
    public void The_audit_log_port_only_appends()
    {
        typeof(IAuditLog).GetMethods().Select(m => m.Name).ShouldBe([nameof(IAuditLog.Append), nameof(IAuditLog.Append), nameof(IAuditLog.Append), nameof(IAuditLog.Append)]);
        typeof(IAuditLog).GetMethods().ShouldAllBe(m => m.ReturnType == typeof(void) && m.GetParameters()[0].ParameterType == typeof(AuditLogEntry));
    }

    [Fact]
    public void An_audit_entry_cannot_be_altered_once_made_and_holds_no_free_text_and_no_date_but_its_own()
    {
        PropertyInfo[] properties = typeof(AuditLogEntry).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(AuditLogEntry).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).ShouldBe([nameof(AuditLogEntry.CandidateBusinessId)]);
        properties.Where(p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) is var t && (t == typeof(DateOnly) || t == typeof(DateTime) || (t == typeof(DateTimeOffset) && p.Name != "At")))
            .Select(p => p.Name).ShouldBeEmpty("no date the candidate gave enters the log");
    }

    [Fact]
    public void A_rationale_cannot_be_altered_once_made_and_holds_only_its_text()
    {
        PropertyInfo[] properties = typeof(AuditRationale).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(AuditRationale).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBe([nameof(ToString)]);
        properties.Select(p => p.Name).ShouldBe([nameof(AuditRationale.AuditEntryId), nameof(AuditRationale.TenantId), nameof(AuditRationale.Text)], ignoreOrder: true);
    }

    public static TheoryData<Type, string[]> AuditLogTypes => new()
    {
        // The rationale's configuration names the entry it belongs to (its foreign key).
        // Spec 0013: the engine details' configuration names the entry too (its foreign key). Spec 0021: so do the export details'.
        // Spec 0022: so do the import details' and the two records of change, whose creation by import names its entry.
        {
            typeof(AuditLogEntry),
            [
                "AnewHr.Persistence.Configurations.AuditLogEntryConfiguration", "AnewHr.Persistence.Configurations.AuditRationaleConfiguration",
                "AnewHr.Persistence.Configurations.AuditEngineDetailConfiguration", "AnewHr.Persistence.Configurations.AuditExportDetailConfiguration",
                "AnewHr.Persistence.Configurations.AuditImportDetailConfiguration", "AnewHr.Persistence.Configurations.CandidateChangeRecordConfiguration",
                "AnewHr.Persistence.Configurations.ApplicationChangeRecordConfiguration",
            ]
        },
        { typeof(AuditRationale), ["AnewHr.Persistence.Configurations.AuditRationaleConfiguration"] },
        { typeof(AuditEngineDetail), ["AnewHr.Persistence.Configurations.AuditEngineDetailConfiguration"] },
        { typeof(AuditExportDetail), ["AnewHr.Persistence.Configurations.AuditExportDetailConfiguration"] },
        { typeof(AuditImportDetail), ["AnewHr.Persistence.Configurations.AuditImportDetailConfiguration"] },
    };

    // Spec 0021, AC-5: an export entry's details cannot change once made and hold two numbers only — no candidate, no
    // title, no file name, no text and no date at all.
    [Fact]
    public void Export_details_cannot_be_altered_once_made_and_hold_only_two_counts()
    {
        PropertyInfo[] properties = typeof(AuditExportDetail).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(AuditExportDetail).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Select(p => (p.Name, p.PropertyType)).ShouldBe(
            [("AuditEntryId", typeof(Guid)), ("TenantId", typeof(Guid)), ("RowsWritten", typeof(short)), ("RowsLeftOut", typeof(short))], ignoreOrder: true);
    }

    // Spec 0022, AC-7: an import entry's details cannot change once made and hold one number only — no candidate, no
    // file name, no value of the file, no text and no date at all.
    [Fact]
    public void Import_details_cannot_be_altered_once_made_and_hold_only_the_count()
    {
        PropertyInfo[] properties = typeof(AuditImportDetail).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(AuditImportDetail).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Select(p => (p.Name, p.PropertyType)).ShouldBe(
            [("AuditEntryId", typeof(Guid)), ("TenantId", typeof(Guid)), ("CandidatesCreated", typeof(short))], ignoreOrder: true);
    }

    // Spec 0013, AC-8: an engine entry's details cannot change once made and hold no prompt, answer, key or personal
    // data: their only texts are the model id and the engine version, each of a fixed shape (domain and database), and
    // they hold no date at all.
    [Fact]
    public void Engine_details_cannot_be_altered_once_made_and_hold_only_the_model_and_engine_version_as_text()
    {
        PropertyInfo[] properties = typeof(AuditEngineDetail).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        typeof(AuditEngineDetail).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Where(p => p.PropertyType == typeof(string)).Select(p => p.Name)
            .ShouldBe([nameof(AuditEngineDetail.Model), nameof(AuditEngineDetail.EngineVersion)], ignoreOrder: true);
        properties.Where(p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) is var t && (t == typeof(DateOnly) || t == typeof(DateTime) || t == typeof(DateTimeOffset)))
            .Select(p => p.Name).ShouldBeEmpty();
        properties.Select(p => p.Name).ShouldBe(
            ["AuditEntryId", "TenantId", "Provider", "Model", "Purpose", "EngineVersion", "Outcome", "Attempts", "DurationMs"], ignoreOrder: true);
    }

    [Theory]
    [MemberData(nameof(AuditLogTypes))]
    public void Only_the_audit_log_the_context_and_the_configurations_touch_the_audit_log_in_persistence(Type type, string[] configurations)
    {
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Persistence", StringComparison.Ordinal) && !t.Namespace.FullName.Contains(".Migrations", StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == type.FullName))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .ShouldBe(["AnewHr.Persistence.Repositories.AuditLog", "AnewHr.Persistence.Contexts.AnewHrDbContext", .. configurations], ignoreOrder: true);
    }

    // Spec 0023, AC-2 and AC-7: the key change records and the call records follow the same rules: append only, no text at
    // all (no key, name, business id or item), no date but their own. Besides its log, the key list reads both (who
    // created or revoked a key is on the key row itself; the newest call record is "last used").
    public static TheoryData<Type, Type, string, string[]> IntegrationRecords => new()
    {
        { typeof(IntegrationKeyChangeRecord), typeof(IIntegrationKeyChangeLog), "AnewHr.Persistence.Repositories.IntegrationKeyChangeLog", [] },
        { typeof(IntegrationCallRecord), typeof(IIntegrationCallLog), "AnewHr.Persistence.Repositories.IntegrationCallLog", ["AnewHr.Persistence.Repositories.IntegrationKeyRepository"] },
    };

    [Theory]
    [MemberData(nameof(IntegrationRecords))]
    public void An_integration_record_log_port_only_appends_and_the_record_cannot_be_altered_and_holds_no_text(Type record, Type port, string log, string[] readers)
    {
        _ = log;
        _ = readers;
        port.GetMethods().Select(m => m.Name).ShouldBe(["Append"]);
        PropertyInfo[] properties = record.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        record.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Where(p => p.PropertyType == typeof(string) || p.PropertyType == typeof(byte[])).Select(p => p.Name).ShouldBeEmpty("no key, name or item can enter the record");
        properties.Where(p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) is var t && (t == typeof(DateOnly) || t == typeof(DateTime) || (t == typeof(DateTimeOffset) && p.Name != "At")))
            .Select(p => p.Name).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(IntegrationRecords))]
    public void Only_its_log_the_context_its_configuration_and_its_readers_touch_an_integration_record_in_persistence(Type record, Type port, string log, string[] readers)
    {
        _ = port;
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Persistence", StringComparison.Ordinal) && !t.Namespace.FullName.Contains(".Migrations", StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == record.FullName))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .ShouldBe([log, "AnewHr.Persistence.Contexts.AnewHrDbContext", $"AnewHr.Persistence.Configurations.{record.Name}Configuration", .. readers], ignoreOrder: true);
    }

    // Spec 0024, AC-7: the webhook endpoint change records and the attempt records follow the same rules: append only, no
    // text at all (no address, secret, name or business id), no date but their own. The change records are appended by their
    // log; the attempt records by the delivery directory alone, in the same short transaction as the delivery's update.
    public static TheoryData<Type, string[]> WebhookRecords => new()
    {
        { typeof(WebhookEndpointChangeRecord), ["AnewHr.Persistence.Repositories.WebhookEndpointChangeLog"] },
        { typeof(WebhookAttemptRecord), ["AnewHr.Persistence.Tenancy.WebhookDeliveryDirectory"] },
    };

    [Theory]
    [MemberData(nameof(WebhookRecords))]
    public void S0024_a_webhook_record_cannot_be_altered_and_holds_no_text(Type record, string[] writers)
    {
        _ = writers;
        PropertyInfo[] properties = record.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        properties.ShouldNotBeEmpty();
        properties.Where(p => p.SetMethod is not null).Select(p => p.Name).ShouldBeEmpty();
        record.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).ShouldBeEmpty();
        properties.Where(p => p.PropertyType == typeof(string) || p.PropertyType == typeof(byte[])).Select(p => p.Name).ShouldBeEmpty("no address, secret, name or business id can enter the record");
        properties.Where(p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) is var t && (t == typeof(DateOnly) || t == typeof(DateTime) || (t == typeof(DateTimeOffset) && p.Name != "At")))
            .Select(p => p.Name).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(WebhookRecords))]
    public void S0024_only_its_writer_the_context_and_its_configuration_touch_a_webhook_record_in_persistence(Type record, string[] writers) =>
        Architecture.Types
            .Where(t => t.Assembly.FullName.StartsWith("AnewHr.Persistence", StringComparison.Ordinal) && !t.Namespace.FullName.Contains(".Migrations", StringComparison.Ordinal))
            .Where(t => t.Dependencies.Any(d => d.Target.FullName == record.FullName))
            .Select(t => t.FullName.Split('+')[0])
            .Distinct()
            .ShouldBe(["AnewHr.Persistence.Contexts.AnewHrDbContext", $"AnewHr.Persistence.Configurations.{record.Name}Configuration", .. writers], ignoreOrder: true);

    [Fact]
    public void S0024_the_endpoint_change_log_port_only_appends() =>
        typeof(IWebhookEndpointChangeLog).GetMethods().Select(m => m.Name).ShouldBe(["Append"]);
}
