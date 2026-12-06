using AnewHr.Domain.Audit;
using AnewHr.Domain.Recruiting;
using Shouldly;

namespace AnewHr.UnitTests.Candidates;

/// <summary>
/// Spec 0022, AC-7 at the domain: an import entry names the actor, the time and the position only; its count sits beside
/// it, 1–500; the records of change name it on a creation only. Every action belongs to exactly one family.
/// </summary>
public sealed class AuditImportEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 23, 30, 0, TimeSpan.FromHours(3));

    private static readonly Guid Tenant = Guid.CreateVersion7();

    private static AuditLogEntry Entry(Guid? position = null) =>
        AuditLogEntry.ForImport(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), position ?? Guid.CreateVersion7(), Now);

    [Fact]
    public void AC7_an_import_entry_holds_the_actor_time_action_and_position_and_nothing_of_an_application()
    {
        Guid actor = Guid.CreateVersion7();
        Guid position = Guid.CreateVersion7();

        AuditLogEntry entry = AuditLogEntry.ForImport(Guid.CreateVersion7(), Tenant, actor, position, Now);

        (entry.TenantId, entry.ActorUserId, entry.Action, entry.PositionId).ShouldBe((Tenant, actor, AuditAction.CandidatesImported, (Guid?)position));
        entry.At.ShouldBe(Now);
        entry.At.Offset.ShouldBe(TimeSpan.Zero, "stored in UTC");
        (entry.ApplicationId, entry.CandidateId, entry.CandidateBusinessId).ShouldBe((null, null, null));
        (entry.FromStage, entry.ToStage, entry.ArchiveReason, entry.MoveReason, entry.BulkMoveId).ShouldBe((null, null, null, null, null));
        Should.Throw<ArgumentException>(() => Entry(Guid.Empty));
    }

    [Fact]
    public void AC7_every_action_belongs_to_exactly_one_family_and_the_import_is_its_own()
    {
        AuditAction.CandidatesImported.IsImport().ShouldBeTrue();
        AuditAction.CandidatesImported.IsPositionAction().ShouldBeTrue();
        Enum.GetValues<AuditAction>().Where(a => a.IsImport()).ShouldBe([AuditAction.CandidatesImported]);
        Enum.GetValues<AuditAction>().ShouldAllBe(a =>
            (a.IsApplicationDecision() ? 1 : 0) + (a.IsEngineAction() ? 1 : 0) + (a.IsExport() ? 1 : 0) + (a.IsImport() ? 1 : 0) == 1);
        Should.Throw<ArgumentException>(() => AuditLogEntry.ForEngine(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), AuditAction.CandidatesImported, Now));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void AC7_the_count_is_one_to_five_hundred(int created) =>
        new AuditImportDetail(Entry(), created).CandidatesCreated.ShouldBe((short)created);

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    [InlineData(-1)]
    public void AC7_a_count_outside_one_to_five_hundred_is_refused(int created) =>
        Should.Throw<ArgumentOutOfRangeException>(() => new AuditImportDetail(Entry(), created));

    [Fact]
    public void AC7_only_an_import_entry_has_import_details()
    {
        AuditLogEntry export = AuditLogEntry.ForExport(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), Guid.CreateVersion7(), Now);

        Should.Throw<ArgumentException>(() => new AuditImportDetail(export, 1));
    }

    [Fact]
    public void AC7_a_record_names_an_import_on_a_creation_only()
    {
        Guid entry = Guid.CreateVersion7();
        new CandidateChangeRecord(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), Guid.CreateVersion7(), CandidateChangeKind.Created, Now, null, ConsentStatus.Given, entry).ImportEntryId.ShouldBe(entry);
        new ApplicationChangeRecord(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), ApplicationChangeKind.Created, Now, ApplicationStage.Screening, entry).ImportEntryId.ShouldBe(entry);

        Should.Throw<ArgumentException>(() => new CandidateChangeRecord(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), Guid.CreateVersion7(), CandidateChangeKind.ConsentRecorded, Now, ConsentStatus.Given, ConsentStatus.Withdrawn, entry));
    }
}
