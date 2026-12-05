using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using Shouldly;

namespace AnewHr.UnitTests.Engine;

/// <summary>Spec 0013, AC-1, AC-2, AC-8: the set-up's transitions, the key rules, and the engine entries of the audit log.</summary>
public sealed class EngineProviderSetupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private static EngineProviderSetup Setup() =>
        EngineProviderSetup.Create(Tenant, EngineProvider.Anthropic, EngineModelCatalogue.ClaudeOpus55, "k1.AAAA", "7Qx2", Now, Actor);

    [Fact]
    public void The_catalogue_offers_Claude_Opus_5_5_first_and_Claude_Sonnet_5_5_for_Anthropic()
    {
        EngineModelCatalogue.ModelsOf(EngineProvider.Anthropic).ShouldBe(["claude-opus-5-5", "claude-sonnet-5-5"]);
        EngineModelCatalogue.DefaultModelOf(EngineProvider.Anthropic).ShouldBe("claude-opus-5-5");
        EngineModelCatalogue.Offers(EngineProvider.Anthropic, "claude-haiku-5-5").ShouldBeFalse();
        EngineModelCatalogue.Offers(EngineProvider.Anthropic, "CLAUDE-OPUS-5-5").ShouldBeFalse();
        EngineModelCatalogue.Offers(EngineProvider.Anthropic, null).ShouldBeFalse();
    }

    [Fact]
    public void AC1_a_new_set_up_is_not_tested_and_keeps_only_the_encrypted_key_and_its_last_four()
    {
        EngineProviderSetup setup = Setup();

        (setup.TenantId, setup.Provider, setup.Model, setup.ProtectedKey, setup.KeyLastFour).ShouldBe((Tenant, EngineProvider.Anthropic, "claude-opus-5-5", "k1.AAAA", "7Qx2"));
        (setup.LastTestOutcome, setup.LastTestedAt).ShouldBe((null, null));
        (setup.UpdatedAt, setup.UpdatedByUserId).ShouldBe((Now, Actor));
    }

    [Fact]
    public void AC1_changing_the_model_keeps_the_key_and_resets_the_test()
    {
        EngineProviderSetup setup = Setup();
        setup.RecordTest(ConnectionTestOutcome.Connected, Now);

        setup.ChangeModel(EngineModelCatalogue.ClaudeSonnet55, Now.AddMinutes(1), Actor);

        (setup.Model, setup.ProtectedKey, setup.KeyLastFour).ShouldBe(("claude-sonnet-5-5", "k1.AAAA", "7Qx2"));
        (setup.LastTestOutcome, setup.LastTestedAt).ShouldBe((null, null));
        setup.UpdatedAt.ShouldBe(Now.AddMinutes(1));
    }

    [Fact]
    public void AC1_replacing_the_key_overwrites_it_and_resets_the_test()
    {
        EngineProviderSetup setup = Setup();
        setup.RecordTest(ConnectionTestOutcome.KeyRejected, Now);

        setup.ReplaceKey("k1.BBBB", "9zZ1", Now.AddMinutes(2), Actor);

        (setup.ProtectedKey, setup.KeyLastFour, setup.Model).ShouldBe(("k1.BBBB", "9zZ1", "claude-opus-5-5"));
        (setup.LastTestOutcome, setup.LastTestedAt).ShouldBe((null, null));
    }

    [Fact]
    public void A_recorded_test_keeps_its_outcome_and_time_but_not_who_last_changed_the_set_up()
    {
        EngineProviderSetup setup = Setup();

        setup.RecordTest(ConnectionTestOutcome.RateLimited, Now.AddHours(1));

        (setup.LastTestOutcome, setup.LastTestedAt).ShouldBe((ConnectionTestOutcome.RateLimited, Now.AddHours(1)));
        setup.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void A_model_not_offered_for_the_provider_or_more_than_four_shown_characters_are_refused()
    {
        Should.Throw<ArgumentException>(() => EngineProviderSetup.Create(Tenant, EngineProvider.Anthropic, "gpt-5", "k1.AAAA", "7Qx2", Now, Actor));
        Should.Throw<ArgumentException>(() => EngineProviderSetup.Create(Tenant, EngineProvider.Anthropic, "claude-opus-5-5", "k1.AAAA", "7Qx2x", Now, Actor));
        Should.Throw<ArgumentException>(() => Setup().ChangeModel("claude-haiku-5-5", Now, Actor));
    }

    [Fact]
    public void S7_the_text_form_of_a_set_up_holds_neither_the_stored_key_nor_its_last_four()
    {
        string text = Setup().ToString();

        text.ShouldNotContain("k1.AAAA");
        text.ShouldNotContain("7Qx2");
    }

    [Theory]
    [InlineData(19, false)]
    [InlineData(20, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void AC2_a_key_is_20_to_300_characters_after_trimming(int length, bool acceptable)
    {
        string key = new('a', length);

        ProviderKeyRules.IsAcceptable(key).ShouldBe(acceptable);
        ProviderKeyRules.IsAcceptable($"  {key}\t ").ShouldBe(acceptable);
    }

    [Theory]
    [InlineData("test-key-aaaaaaa bbbbbbbbbb")]
    [InlineData("test-key-aaaaaaa\tbbbbbbbbbb")]
    [InlineData("test-key-aaaaaaa\nbbbbbbbbbb")]
    [InlineData("test-key-aaaaaaa\u0007bbbbbbbbbb")]
    [InlineData("test-key-aaaaaaa bbbbbbbbbb")]
    [InlineData("test-key-aaaaaaa​bbbbbbbbbb")]
    public void AC2_a_key_holding_a_space_tab_or_control_character_is_refused(string key)
    {
        ProviderKeyRules.HoldsInvalidCharacter(key).ShouldBeTrue();
        ProviderKeyRules.IsAcceptable(key).ShouldBeFalse();
    }

    [Fact]
    public void A_character_is_a_code_point_as_the_database_counts_it()
    {
        // 19 emoji are 38 UTF-16 units but 19 characters: too short, whatever the UTF-16 length says (Known traps).
        string emoji = string.Concat(Enumerable.Repeat("\U0001F511", 19));

        ProviderKeyRules.LengthOf(emoji).ShouldBe(19);
        ProviderKeyRules.IsAcceptable(emoji).ShouldBeFalse();
        ProviderKeyRules.LastFourOf("test-key-abcdefghij\U0001F511").ShouldBe("hij\U0001F511");
    }

    [Fact]
    public void The_last_four_are_those_of_the_trimmed_key()
    {
        ProviderKeyRules.LastFourOf("  test-key-0123456789-7Qx2  ").ShouldBe("7Qx2");
    }

    [Fact]
    public void AC8_an_engine_entry_names_no_application_and_refuses_a_decision_action()
    {
        AuditLogEntry entry = AuditLogEntry.ForEngine(Guid.NewGuid(), Tenant, Actor, AuditAction.EngineCalled, Now);

        (entry.ApplicationId, entry.CandidateId, entry.CandidateBusinessId, entry.PositionId, entry.FromStage, entry.ToStage, entry.ArchiveReason)
            .ShouldBe((null, null, null, null, null, null, null));
        Should.Throw<ArgumentException>(() => AuditLogEntry.ForEngine(Guid.NewGuid(), Tenant, Actor, AuditAction.ApplicationMoved, Now));
    }

    [Fact]
    public void AC8_a_call_detail_holds_the_figures_and_a_set_up_change_only_provider_and_model()
    {
        AuditLogEntry call = AuditLogEntry.ForEngine(Guid.NewGuid(), Tenant, Actor, AuditAction.EngineCalled, Now);
        AuditEngineDetail detail = AuditEngineDetail.ForCall(call, EngineProvider.Anthropic, "claude-opus-5-5", EnginePurpose.ConnectionTest, "1.0.0+abc/connection-test-1", EngineOutcome.Succeeded, 1, TimeSpan.FromMilliseconds(1234.4));
        (detail.AuditEntryId, detail.TenantId, detail.Attempts, detail.DurationMs, detail.Outcome).ShouldBe((call.Id, Tenant, (short?)1, (int?)1234, (EngineOutcome?)EngineOutcome.Succeeded));

        AuditLogEntry saved = AuditLogEntry.ForEngine(Guid.NewGuid(), Tenant, Actor, AuditAction.EngineProviderSaved, Now);
        AuditEngineDetail change = AuditEngineDetail.ForSetupChange(saved, EngineProvider.Anthropic, "claude-sonnet-5-5");
        (change.Purpose, change.EngineVersion, change.Outcome, change.Attempts, change.DurationMs).ShouldBe((null, null, null, null, null));
        change.Model.ShouldBe("claude-sonnet-5-5");
    }

    [Fact]
    public void AC8_details_refuse_a_wrong_entry_a_shapeless_model_or_version_and_a_provider_without_a_set_up()
    {
        AuditLogEntry call = AuditLogEntry.ForEngine(Guid.NewGuid(), Tenant, Actor, AuditAction.EngineCalled, Now);
        AuditLogEntry saved = AuditLogEntry.ForEngine(Guid.NewGuid(), Tenant, Actor, AuditAction.EngineProviderSaved, Now);

        Should.Throw<ArgumentException>(() => AuditEngineDetail.ForSetupChange(call, EngineProvider.Anthropic, "claude-opus-5-5"));
        Should.Throw<ArgumentException>(() => AuditEngineDetail.ForCall(saved, EngineProvider.Anthropic, "claude-opus-5-5", EnginePurpose.ConnectionTest, "1/x", EngineOutcome.Succeeded, 1, TimeSpan.Zero));
        Should.Throw<ArgumentException>(() => AuditEngineDetail.ForCall(call, EngineProvider.Anthropic, "Ayşe Yılmaz", EnginePurpose.ConnectionTest, "1/x", EngineOutcome.Succeeded, 1, TimeSpan.Zero));
        Should.Throw<ArgumentException>(() => AuditEngineDetail.ForCall(call, EngineProvider.Anthropic, "claude-opus-5-5", EnginePurpose.ConnectionTest, "a prompt text", EngineOutcome.Succeeded, 1, TimeSpan.Zero));
        Should.Throw<ArgumentException>(() => AuditEngineDetail.ForCall(call, null, null, EnginePurpose.ConnectionTest, "1/x", EngineOutcome.Succeeded, 0, TimeSpan.Zero));
        Should.Throw<ArgumentException>(() => AuditEngineDetail.ForCall(call, EngineProvider.Anthropic, "claude-opus-5-5", EnginePurpose.ConnectionTest, "1/x", EngineOutcome.NotConfigured, 0, TimeSpan.Zero));
        AuditEngineDetail.ForCall(call, null, null, EnginePurpose.ConnectionTest, "1/x", EngineOutcome.NotConfigured, 0, TimeSpan.Zero).Provider.ShouldBeNull();
    }
}
