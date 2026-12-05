using AnewHr.Application.Common.Errors;
using AnewHr.Application.Features.EngineProviders.Commands.ChangeEngineModel;
using AnewHr.Application.Features.EngineProviders.Commands.RemoveEngineProvider;
using AnewHr.Application.Features.EngineProviders.Commands.ReplaceEngineKey;
using AnewHr.Application.Features.EngineProviders.Commands.SaveEngineProvider;
using AnewHr.Application.Features.EngineProviders.Commands.TestEngineConnection;
using AnewHr.Application.Features.EngineProviders.Queries.GetEngineProvider;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using Shouldly;

namespace AnewHr.UnitTests.Engine;

/// <summary>Spec 0013, AC-1, AC-3, AC-4, AC-8: the set-up's commands against the in-memory store and the fake provider.</summary>
public sealed class EngineProviderCommandTests
{
    private readonly EngineTestBed _bed = new();

    private static CancellationToken Ct => EngineTestBed.Ct;

    private Task<EngineProviderView> GetAsync() => new GetEngineProviderQueryHandler(_bed.Store).Handle(new GetEngineProviderQuery(), Ct);

    private Task<EngineProviderView> SaveAsync(string key = EngineTestBed.KeyA, string model = EngineModelCatalogue.ClaudeOpus55) =>
        new SaveEngineProviderCommandHandler(_bed.Management).Handle(new SaveEngineProviderCommand("Anthropic", model, key), Ct);

    private Task<EngineProviderView> ChangeModelAsync(string model, uint version) =>
        new ChangeEngineModelCommandHandler(_bed.Management).Handle(new ChangeEngineModelCommand(model, version), Ct);

    private Task<EngineProviderView> ReplaceKeyAsync(string key, uint version) =>
        new ReplaceEngineKeyCommandHandler(_bed.Management).Handle(new ReplaceEngineKeyCommand(key, version), Ct);

    private Task<EngineProviderView> RemoveAsync(uint version) =>
        new RemoveEngineProviderCommandHandler(_bed.Management).Handle(new RemoveEngineProviderCommand(version), Ct);

    private Task<TestEngineConnectionResponse> TestAsync(uint version) =>
        new TestEngineConnectionCommandHandler(_bed.Management, [_bed.Provider], _bed.ProductVersion).Handle(new TestEngineConnectionCommand(version), Ct);

    [Fact]
    public async Task AC1_no_set_up_shows_not_configured_and_the_choices_with_Opus_preselected()
    {
        EngineProviderView view = await GetAsync();

        (view.Configured, view.Setup).ShouldBe((false, null));
        EngineProviderChoice choice = view.Choices.ShouldHaveSingleItem();
        (choice.Provider, choice.DefaultModel).ShouldBe((EngineProvider.Anthropic, "claude-opus-5-5"));
        choice.Models.ShouldBe(["claude-opus-5-5", "claude-sonnet-5-5"]);
    }

    [Fact]
    public async Task AC1_AC3_AC8_saving_shows_the_last_four_and_not_tested_stores_only_ciphertext_and_appends_one_entry()
    {
        EngineProviderView view = await SaveAsync("  " + EngineTestBed.KeyA + "  ");

        EngineProviderSetupView setup = view.Setup.ShouldNotBeNull();
        (setup.Provider, setup.Model, setup.KeyLastFour, setup.LastTestOutcome, setup.LastTestedAt).ShouldBe(
            (EngineProvider.Anthropic, "claude-opus-5-5", "7Qx2", null, null));
        EngineProviderSetup stored = _bed.Store.Setups[_bed.AdminA.TenantId!.Value];
        stored.ProtectedKey.ShouldNotContain(EngineTestBed.KeyA);
        _bed.Protector.Unprotect(stored.ProtectedKey, stored.TenantId)!.Reveal().ShouldBe(EngineTestBed.KeyA, "trimmed");
        (AuditLogEntry entry, AuditEngineDetail detail) = _bed.Store.Entries.ShouldHaveSingleItem();
        (entry.Action, detail.Provider, detail.Model, detail.Outcome).ShouldBe((AuditAction.EngineProviderSaved, (EngineProvider?)EngineProvider.Anthropic, "claude-opus-5-5", (EngineOutcome?)null));
        (await GetAsync()).Setup!.Version.ShouldBe(setup.Version);
    }

    [Fact]
    public async Task AC1_saving_when_a_set_up_exists_is_refused_and_appends_nothing()
    {
        await SaveAsync();

        (await Should.ThrowAsync<ConflictException>(SaveAsync(EngineTestBed.KeyB))).Code.ShouldBe(ConflictException.EngineProviderExists);
        _bed.Store.Setups[_bed.AdminA.TenantId!.Value].KeyLastFour.ShouldBe("7Qx2");
        _bed.Store.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC1_changing_the_model_keeps_the_key_resets_the_test_and_appends_one_entry()
    {
        EngineProviderView saved = await SaveAsync();
        TestEngineConnectionResponse tested = await TestAsync(saved.Setup!.Version);
        tested.Kept.ShouldBeTrue();
        uint version = (await GetAsync()).Setup!.Version;

        EngineProviderSetupView changed = (await ChangeModelAsync(EngineModelCatalogue.ClaudeSonnet55, version)).Setup!;

        (changed.Model, changed.KeyLastFour, changed.LastTestOutcome).ShouldBe(("claude-sonnet-5-5", "7Qx2", null));
        _bed.Store.Entries.Select(e => e.Entry.Action).ShouldBe([AuditAction.EngineProviderSaved, AuditAction.EngineCalled, AuditAction.EngineModelChanged]);
        _bed.Store.Entries[^1].Detail.Model.ShouldBe("claude-sonnet-5-5");
    }

    [Fact]
    public async Task AC1_replacing_the_key_shows_the_new_last_four_and_not_tested()
    {
        EngineProviderView saved = await SaveAsync();

        EngineProviderSetupView replaced = (await ReplaceKeyAsync(EngineTestBed.KeyB, saved.Setup!.Version)).Setup!;

        (replaced.KeyLastFour, replaced.LastTestOutcome, replaced.Model).ShouldBe(("9zZ1", null, "claude-opus-5-5"));
        EngineProviderSetup stored = _bed.Store.Setups[_bed.AdminA.TenantId!.Value];
        _bed.Protector.Unprotect(stored.ProtectedKey, stored.TenantId)!.Reveal().ShouldBe(EngineTestBed.KeyB);
        _bed.Store.Entries[^1].Entry.Action.ShouldBe(AuditAction.EngineKeyReplaced);
    }

    [Fact]
    public async Task AC1_removing_deletes_the_set_up_and_its_key_and_appends_one_entry()
    {
        EngineProviderView saved = await SaveAsync();

        EngineProviderView removed = await RemoveAsync(saved.Setup!.Version);

        (removed.Configured, removed.Setup).ShouldBe((false, null));
        _bed.Store.Setups.ShouldBeEmpty();
        (_bed.Store.Entries[^1].Entry.Action, _bed.Store.Entries[^1].Detail.Model).ShouldBe((AuditAction.EngineProviderRemoved, "claude-opus-5-5"));
    }

    [Fact]
    public async Task AC1_a_change_from_an_outdated_view_is_changed_meanwhile_and_the_other_change_stays()
    {
        EngineProviderView saved = await SaveAsync();
        uint outdated = saved.Setup!.Version;
        await ChangeModelAsync(EngineModelCatalogue.ClaudeSonnet55, outdated);
        int entries = _bed.Store.Entries.Count;

        (await Should.ThrowAsync<ConflictException>(ReplaceKeyAsync(EngineTestBed.KeyB, outdated))).Code.ShouldBe(ConflictException.EngineProviderChanged);
        (await Should.ThrowAsync<ConflictException>(ChangeModelAsync(EngineModelCatalogue.ClaudeOpus55, outdated))).Code.ShouldBe(ConflictException.EngineProviderChanged);
        (await Should.ThrowAsync<ConflictException>(RemoveAsync(outdated))).Code.ShouldBe(ConflictException.EngineProviderChanged);
        (await Should.ThrowAsync<ConflictException>(TestAsync(outdated))).Code.ShouldBe(ConflictException.EngineProviderChanged);

        EngineProviderSetup stored = _bed.Store.Setups[_bed.AdminA.TenantId!.Value];
        (stored.Model, stored.KeyLastFour).ShouldBe(("claude-sonnet-5-5", "7Qx2"));
        _bed.Store.Entries.Count.ShouldBe(entries, "a refused change appends nothing");
    }

    [Fact]
    public async Task AC1_a_change_that_loses_the_save_race_is_changed_meanwhile_and_appends_nothing()
    {
        EngineProviderView saved = await SaveAsync();
        _bed.Store.ChangedOnNextSave = true;

        (await Should.ThrowAsync<ConflictException>(ReplaceKeyAsync(EngineTestBed.KeyB, saved.Setup!.Version))).Code.ShouldBe(ConflictException.EngineProviderChanged);
        _bed.Store.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC4_the_answered_test_time_has_the_stored_precision_of_microseconds()
    {
        EngineProviderView saved = await SaveAsync();
        _bed.Time.Advance(TimeSpan.FromTicks(1_234_567)); // 0.1234567 s: the 7 below a microsecond are cut

        TestEngineConnectionResponse result = await TestAsync(saved.Setup!.Version);

        DateTimeOffset microseconds = new(_bed.Time.GetUtcNow().UtcTicks - 7, TimeSpan.Zero);
        result.TestedAt.ShouldBe(microseconds, "PostgreSQL keeps microseconds: the answer is the value a read gives back (VERIFY Info-4)");
        (await GetAsync()).Setup!.LastTestedAt.ShouldBe(microseconds);
    }

    [Fact]
    public async Task AC1_the_answered_change_time_has_the_stored_precision_of_microseconds()
    {
        _bed.Time.Advance(TimeSpan.FromTicks(1_234_567)); // 0.1234567 s: the 7 below a microsecond are cut
        DateTimeOffset Microseconds() => new(_bed.Time.GetUtcNow().UtcTicks - 7, TimeSpan.Zero);

        EngineProviderSetupView saved = (await SaveAsync()).Setup!;
        saved.UpdatedAt.ShouldBe(Microseconds(), "PostgreSQL keeps microseconds: the answer is the value a read gives back (VERIFY round 2, Info-2)");
        _bed.Store.Setups[_bed.AdminA.TenantId!.Value].UpdatedAt.ShouldBe(Microseconds(), "stored as answered");

        _bed.Time.Advance(TimeSpan.FromSeconds(1));
        EngineProviderSetupView changed = (await ChangeModelAsync(EngineModelCatalogue.ClaudeSonnet55, saved.Version)).Setup!;
        changed.UpdatedAt.ShouldBe(Microseconds());

        _bed.Time.Advance(TimeSpan.FromSeconds(1));
        EngineProviderSetupView replaced = (await ReplaceKeyAsync(EngineTestBed.KeyB, changed.Version)).Setup!;
        replaced.UpdatedAt.ShouldBe(Microseconds());
        _bed.Store.Setups[_bed.AdminA.TenantId!.Value].UpdatedAt.ShouldBe(Microseconds(), "stored as answered");
    }

    [Fact]
    public async Task AC4_a_test_is_kept_with_its_time_and_appends_one_engine_call_entry()
    {
        EngineProviderView saved = await SaveAsync();
        _bed.Provider.TestOutcome = ConnectionTestOutcome.RateLimited;

        TestEngineConnectionResponse result = await TestAsync(saved.Setup!.Version);

        result.ShouldBe(new TestEngineConnectionResponse(ConnectionTestOutcome.RateLimited, _bed.Time.GetUtcNow(), true));
        EngineProviderSetupView shown = (await GetAsync()).Setup!;
        (shown.LastTestOutcome, shown.LastTestedAt).ShouldBe((ConnectionTestOutcome.RateLimited, _bed.Time.GetUtcNow()));
        (AuditLogEntry entry, AuditEngineDetail detail) = _bed.Store.Entries[^1];
        (entry.Action, detail.Purpose, detail.Outcome, detail.Attempts, detail.EngineVersion).ShouldBe(
            (AuditAction.EngineCalled, (EnginePurpose?)EnginePurpose.ConnectionTest, (EngineOutcome?)EngineOutcome.RateLimited, (short?)1, "1.4.0+0123abc/connection-test-1"));
        _bed.Provider.ModelsSeen.ShouldBe(["claude-opus-5-5"]);
        _bed.Provider.Requests.ShouldBeEmpty("a test sends no prompt");
    }

    [Theory]
    [InlineData(ConnectionTestOutcome.Connected, EngineOutcome.Succeeded)]
    [InlineData(ConnectionTestOutcome.KeyRejected, EngineOutcome.KeyRejected)]
    [InlineData(ConnectionTestOutcome.ModelNotAvailable, EngineOutcome.ModelNotAvailable)]
    [InlineData(ConnectionTestOutcome.Unreachable, EngineOutcome.Unreachable)]
    [InlineData(ConnectionTestOutcome.RateLimited, EngineOutcome.RateLimited)]
    public async Task AC4_every_outcome_is_shown_kept_and_recorded(ConnectionTestOutcome outcome, EngineOutcome recorded)
    {
        EngineProviderView saved = await SaveAsync();
        _bed.Provider.TestOutcome = outcome;

        (await TestAsync(saved.Setup!.Version)).Outcome.ShouldBe(outcome);

        (await GetAsync()).Setup!.LastTestOutcome.ShouldBe(outcome);
        _bed.Store.Entries[^1].Detail.Outcome.ShouldBe(recorded);
    }

    [Fact]
    public async Task AC4_a_test_with_no_set_up_is_refused_and_appends_nothing()
    {
        (await Should.ThrowAsync<ConflictException>(TestAsync(1))).Code.ShouldBe(ConflictException.EngineProviderNotConfigured);
        _bed.Store.Entries.ShouldBeEmpty();
        _bed.Provider.Tests.ShouldBe(0);
    }

    [Fact]
    public async Task AC4_a_test_that_ran_while_the_key_changed_shows_its_outcome_but_does_not_keep_it()
    {
        EngineProviderView saved = await SaveAsync();
        uint version = saved.Setup!.Version;
        EngineProviderSetup stored = _bed.Store.Setups[_bed.AdminA.TenantId!.Value];
        _bed.Provider.DuringTest = () =>
        {
            stored.ReplaceKey(_bed.Protector.Protect(Application.Common.Engine.ProviderApiKey.FromEntered(EngineTestBed.KeyB), stored.TenantId), "9zZ1", _bed.Time.GetUtcNow(), _bed.AdminA.UserId!.Value);
            _bed.Store.ChangeElsewhere(stored.TenantId);
            return Task.CompletedTask;
        };

        TestEngineConnectionResponse result = await TestAsync(version);

        (result.Outcome, result.Kept).ShouldBe((ConnectionTestOutcome.Connected, false));
        (await GetAsync()).Setup!.LastTestOutcome.ShouldBeNull();
        _bed.Store.Entries[^1].Detail.Outcome.ShouldBe(EngineOutcome.Succeeded, "the call itself is still recorded");
    }

    [Fact]
    public async Task AC3_a_test_with_a_key_copied_from_another_organization_is_key_rejected_without_reaching_the_provider()
    {
        EngineProviderSetup theirs = _bed.Seed(_bed.AdminA);
        _bed.Store.Seed(EngineProviderSetup.Create(_bed.AdminB.TenantId!.Value, EngineProvider.Anthropic, theirs.Model, theirs.ProtectedKey, theirs.KeyLastFour, _bed.Time.GetUtcNow(), _bed.AdminB.UserId!.Value));
        _bed.Actor = _bed.AdminB;

        TestEngineConnectionResponse result = await TestAsync((await GetAsync()).Setup!.Version);

        result.Outcome.ShouldBe(ConnectionTestOutcome.KeyRejected);
        _bed.Provider.Tests.ShouldBe(0);
        _bed.Store.Entries.ShouldHaveSingleItem().Detail.Attempts.ShouldBe((short)0);
    }

    [Fact]
    public async Task AC5_an_administrator_reads_and_changes_only_their_own_organization_s_set_up()
    {
        await SaveAsync();
        _bed.Actor = _bed.AdminB;

        (await GetAsync()).Configured.ShouldBeFalse();
        (await Should.ThrowAsync<ConflictException>(RemoveAsync(1))).Code.ShouldBe(ConflictException.EngineProviderChanged);
        _bed.Store.Setups.Count.ShouldBe(1);
    }

    [Fact]
    public void S7_commands_carrying_the_key_print_none_of_it()
    {
        new SaveEngineProviderCommand("Anthropic", "claude-opus-5-5", EngineTestBed.KeyA).ToString().ShouldNotContain("test-key");
        new ReplaceEngineKeyCommand(EngineTestBed.KeyA, 3).ToString().ShouldNotContain("7Qx2");
    }
}
