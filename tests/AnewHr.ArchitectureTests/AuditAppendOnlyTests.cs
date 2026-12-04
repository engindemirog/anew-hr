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
}
