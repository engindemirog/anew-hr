using AnewHr.Domain.Audit;
using Shouldly;

namespace AnewHr.UnitTests.Pipeline;

/// <summary>Spec 0021, AC-5 at the domain: an export entry names the actor, the time and the position only; its counts sit beside it, bounded.</summary>
public sealed class AuditExportEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 23, 30, 0, TimeSpan.FromHours(3));

    private static readonly Guid Tenant = Guid.CreateVersion7();

    private static AuditLogEntry Entry(Guid? position = null) =>
        AuditLogEntry.ForExport(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), position ?? Guid.CreateVersion7(), Now);

    [Fact]
    public void AC5_an_export_entry_holds_the_actor_time_action_and_position_and_nothing_of_an_application()
    {
        Guid actor = Guid.CreateVersion7();
        Guid position = Guid.CreateVersion7();

        AuditLogEntry entry = AuditLogEntry.ForExport(Guid.CreateVersion7(), Tenant, actor, position, Now);

        (entry.TenantId, entry.ActorUserId, entry.Action, entry.PositionId).ShouldBe((Tenant, actor, AuditAction.ApplicationsExported, (Guid?)position));
        entry.At.ShouldBe(Now);
        entry.At.Offset.ShouldBe(TimeSpan.Zero, "stored in UTC");
        (entry.ApplicationId, entry.CandidateId, entry.CandidateBusinessId).ShouldBe((null, null, null));
        (entry.FromStage, entry.ToStage, entry.ArchiveReason, entry.MoveReason, entry.BulkMoveId).ShouldBe((null, null, null, null, null));
    }

    [Fact]
    public void AC5_an_export_entry_names_a_position()
    {
        Should.Throw<ArgumentException>(() => Entry(Guid.Empty));
    }

    [Fact]
    public void AC5_the_export_action_is_neither_a_decision_nor_an_engine_action()
    {
        AuditAction.ApplicationsExported.IsExport().ShouldBeTrue();
        AuditAction.ApplicationsExported.IsApplicationDecision().ShouldBeFalse();
        AuditAction.ApplicationsExported.IsEngineAction().ShouldBeFalse();
        Enum.GetValues<AuditAction>().Where(a => a.IsExport()).ShouldBe([AuditAction.ApplicationsExported]);
        Enum.GetValues<AuditAction>().Count(a => a.IsEngineAction()).ShouldBe(5);
        // Amended by plan 0022 (A-11): spec 0022's import is a fourth family of actions; every action still belongs to one.
        Enum.GetValues<AuditAction>().ShouldAllBe(a => a.IsApplicationDecision() || a.IsEngineAction() || a.IsExport() || a.IsImport());
        Should.Throw<ArgumentException>(() => AuditLogEntry.ForEngine(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), AuditAction.ApplicationsExported, Now));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(500, 0)]
    [InlineData(0, 500)]
    [InlineData(498, 2)]
    public void AC5_the_counts_are_kept_as_given_within_the_boards_limit(int written, int leftOut)
    {
        AuditLogEntry entry = Entry();

        var detail = new AuditExportDetail(entry, written, leftOut);

        (detail.AuditEntryId, detail.TenantId, detail.RowsWritten, detail.RowsLeftOut).ShouldBe((entry.Id, Tenant, (short)written, (short)leftOut));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(501, 0)]
    [InlineData(0, 501)]
    [InlineData(300, 201)]
    public void AC5_counts_outside_the_boards_limit_are_refused(int written, int leftOut)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new AuditExportDetail(Entry(), written, leftOut));
    }

    [Fact]
    public void AC5_export_details_belong_to_an_export_entry_only()
    {
        AuditLogEntry engine = AuditLogEntry.ForEngine(Guid.CreateVersion7(), Tenant, Guid.CreateVersion7(), AuditAction.EngineCalled, Now);

        Should.Throw<ArgumentException>(() => new AuditExportDetail(engine, 1, 0));
        Should.Throw<ArgumentException>(() => AuditEngineDetail.ForSetupChange(Entry(), Domain.Engine.EngineProvider.Anthropic, "claude-opus-5-5"));
    }
}
