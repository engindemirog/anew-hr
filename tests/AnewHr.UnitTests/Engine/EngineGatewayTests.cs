using System.Text.Json;
using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using Microsoft.Extensions.AI;
using Shouldly;

namespace AnewHr.UnitTests.Engine;

/// <summary>
/// Spec 0013, AC-5, AC-6, AC-7, AC-8 (BR-05, S2, S4, S6, S7): the gateway sends instructions and data apart, accepts
/// only the task's shape, re-asks at most twice, reports every provider failure as <i>Engine unavailable</i>, bounds each
/// attempt at 120 seconds, uses only the caller's organization's key, and appends exactly one audit entry per call
/// with no content in it. Every test runs against the fake provider (AC-9).
/// </summary>
public sealed class EngineGatewayTests
{
    private const string PostingText = "Backend developer, five years of C#. Contact Ayşe Yılmaz, ayse@example.com.";
    private const string Valid = """{"label":"Backend","verdict":"met","quotes":["five years of C#"]}""";

    private static readonly EngineTask<ProbeInput, ProbeAnswer> Task = new(EnginePurpose.ConnectionTest, "Read the posting and answer in the given shape.", "probe-1");

    private readonly EngineTestBed _bed = new();

    private static ProbeInput Input => new(PromptText.FromPostingText(PostingText), 3, ProbeVerdict.Uncertain);

    private Task<EngineResult<ProbeAnswer>> RunAsync(CancellationToken? token = null) => _bed.Gateway.RunAsync(Task, Input, token ?? EngineTestBed.Ct);

    [Fact]
    public async Task AC7_a_valid_answer_is_accepted_as_given_after_one_attempt()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer(Valid);

        EngineResult<ProbeAnswer> result = await RunAsync();

        result.IsAnswered.ShouldBeTrue();
        result.Value.ShouldBe(new ProbeAnswer("Backend", ProbeVerdict.Met, ["five years of C#"]), new ProbeAnswerComparer());
        _bed.Provider.Requests.Count.ShouldBe(1);
        (AuditLogEntry entry, AuditEngineDetail detail) = _bed.Store.Entries.ShouldHaveSingleItem();
        (entry.Action, entry.ActorUserId, entry.TenantId).ShouldBe((AuditAction.EngineCalled, _bed.AdminA.UserId!.Value, _bed.AdminA.TenantId!.Value));
        (detail.Provider, detail.Model, detail.Purpose, detail.Outcome, detail.Attempts).ShouldBe(
            (EngineProvider.Anthropic, "claude-opus-5-5", EnginePurpose.ConnectionTest, EngineOutcome.Succeeded, (short)1));
        detail.EngineVersion.ShouldBe("1.4.0+0123abc/probe-1");
    }

    public static TheoryData<string, string> InvalidAnswers => new()
    {
        { "not JSON", """{"label":"Backend","verdict":"met","quotes":["x"]""" },
        { "missing field", """{"label":"Backend","verdict":"met"}""" },
        { "extra field", """{"label":"Backend","verdict":"met","quotes":[],"score":0.9}""" },
        { "value outside its list", """{"label":"Backend","verdict":"maybe","quotes":[]}""" },
        { "enum as a number", """{"label":"Backend","verdict":1,"quotes":[]}""" },
        { "null where none is allowed", """{"label":null,"verdict":"met","quotes":[]}""" },
        { "a field twice", """{"label":"A","label":"B","verdict":"met","quotes":[]}""" },
        { "prose", "The candidate meets the backend criterion." },
        { "code fence", "```json\n" + Valid + "\n```" },
        { "empty", "" },
    };

    [Theory]
    [MemberData(nameof(InvalidAnswers))]
    public async Task AC7_an_invalid_answer_is_asked_again_and_a_valid_second_one_is_accepted(string kind, string invalid)
    {
        _ = kind;
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer(invalid);
        _bed.Provider.Answer(Valid);

        EngineResult<ProbeAnswer> result = await RunAsync();

        result.IsAnswered.ShouldBeTrue();
        result.Value!.Label.ShouldBe("Backend");
        _bed.Provider.Requests.Count.ShouldBe(2);
        _bed.Store.Entries.ShouldHaveSingleItem().Detail.Attempts.ShouldBe((short)2);
    }

    [Fact]
    public async Task AC7_a_valid_third_answer_is_accepted()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer("prose");
        _bed.Provider.Answer("""{"label":"x"}""");
        _bed.Provider.Answer(Valid);

        EngineResult<ProbeAnswer> result = await RunAsync();

        result.IsAnswered.ShouldBeTrue();
        _bed.Store.Entries.ShouldHaveSingleItem().Detail.Attempts.ShouldBe((short)3);
    }

    [Fact]
    public async Task AC7_three_invalid_answers_give_engine_unavailable_invalid_answer_and_no_value()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer("prose");
        _bed.Provider.Answer("""{"label":"Backend","verdict":"met"}""");
        _bed.Provider.Answer("""{"label":"Backend","verdict":"maybe","quotes":[]}""");
        _bed.Provider.Answer(Valid);

        EngineResult<ProbeAnswer> result = await RunAsync();

        (result.IsAnswered, result.Value, result.Unavailable).ShouldBe((false, null, EngineUnavailableReason.InvalidAnswer));
        _bed.Provider.Requests.Count.ShouldBe(3);
        _bed.Provider.Answers.Count.ShouldBe(1, "no fourth attempt");
        AuditEngineDetail detail = _bed.Store.Entries.ShouldHaveSingleItem().Detail;
        (detail.Outcome, detail.Attempts).ShouldBe((EngineOutcome.InvalidAnswer, (short)3));
    }

    [Theory]
    [InlineData(EngineUnavailableReason.KeyRejected, EngineOutcome.KeyRejected)]
    [InlineData(EngineUnavailableReason.ModelNotAvailable, EngineOutcome.ModelNotAvailable)]
    [InlineData(EngineUnavailableReason.Unreachable, EngineOutcome.Unreachable)]
    [InlineData(EngineUnavailableReason.RateLimited, EngineOutcome.RateLimited)]
    public async Task AC7_a_provider_failure_ends_the_call_after_one_gateway_attempt(EngineUnavailableReason reason, EngineOutcome outcome)
    {
        // The adapter makes its own quick retries for passing failures (AnthropicProviderAdapterTests); the gateway
        // does not ask again after a provider failure.
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Fail(reason);
        _bed.Provider.Answer(Valid);

        EngineResult<ProbeAnswer> result = await RunAsync();

        (result.Value, result.Unavailable).ShouldBe((null, reason));
        _bed.Provider.Requests.Count.ShouldBe(1);
        AuditEngineDetail detail = _bed.Store.Entries.ShouldHaveSingleItem().Detail;
        (detail.Outcome, detail.Attempts).ShouldBe((outcome, (short)1));
    }

    [Fact]
    public async Task AC7_an_attempt_past_120_seconds_gives_engine_unavailable_time_limit()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Hang();

        Task<EngineResult<ProbeAnswer>> running = RunAsync();
        _bed.Time.Advance(TimeSpan.FromSeconds(119));
        running.IsCompleted.ShouldBeFalse("not yet at 119 seconds");
        _bed.Time.Advance(TimeSpan.FromSeconds(1));
        EngineResult<ProbeAnswer> result = await running;

        result.Unavailable.ShouldBe(EngineUnavailableReason.TimeLimit);
        AuditEngineDetail detail = _bed.Store.Entries.ShouldHaveSingleItem().Detail;
        (detail.Outcome, detail.Attempts, detail.DurationMs).ShouldBe((EngineOutcome.TimeLimit, (short)1, (int?)120_000));
    }

    [Fact]
    public async Task AC7_AC8_a_missing_set_up_gives_not_configured_reaches_no_provider_and_is_recorded()
    {
        EngineResult<ProbeAnswer> result = await RunAsync();

        result.Unavailable.ShouldBe(EngineUnavailableReason.NotConfigured);
        _bed.Provider.Requests.ShouldBeEmpty();
        AuditEngineDetail detail = _bed.Store.Entries.ShouldHaveSingleItem().Detail;
        (detail.Provider, detail.Model, detail.Outcome, detail.Attempts).ShouldBe(((EngineProvider?)null, (string?)null, (EngineOutcome?)EngineOutcome.NotConfigured, (short?)0));
    }

    [Fact]
    public async Task AC8_a_cancelled_call_is_recorded_as_cancelled_and_the_cancellation_goes_on()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Hang();
        using var cancel = new CancellationTokenSource();

        Task<EngineResult<ProbeAnswer>> running = RunAsync(cancel.Token);
        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(running);
        _bed.Store.Entries.ShouldHaveSingleItem().Detail.Outcome.ShouldBe(EngineOutcome.Cancelled);
    }

    [Fact]
    public async Task AC5_S4_each_organization_s_call_uses_only_its_own_key_and_one_without_a_set_up_is_not_configured()
    {
        _bed.Seed(_bed.AdminA, EngineTestBed.KeyA);
        _bed.Provider.Answer(Valid);

        (await RunAsync()).IsAnswered.ShouldBeTrue();
        _bed.Actor = _bed.AdminB;
        (await RunAsync()).Unavailable.ShouldBe(EngineUnavailableReason.NotConfigured);
        _bed.Seed(_bed.AdminB, EngineTestBed.KeyB);
        _bed.Provider.Answer(Valid);
        (await RunAsync()).IsAnswered.ShouldBeTrue();

        _bed.Provider.KeysSeen.ShouldBe(["7Qx2", "9zZ1"]);
        _bed.Store.Entries.Select(e => e.Entry.TenantId).ShouldBe([_bed.AdminA.TenantId!.Value, _bed.AdminB.TenantId!.Value, _bed.AdminB.TenantId!.Value]);
    }

    [Fact]
    public async Task AC3_a_stored_key_copied_from_another_organization_is_rejected_without_reaching_the_provider()
    {
        EngineProviderSetup theirs = _bed.Seed(_bed.AdminA, EngineTestBed.KeyA);
        _bed.Store.Seed(EngineProviderSetup.Create(_bed.AdminB.TenantId!.Value, EngineProvider.Anthropic, theirs.Model, theirs.ProtectedKey, theirs.KeyLastFour, _bed.Time.GetUtcNow(), _bed.AdminB.UserId!.Value));
        _bed.Actor = _bed.AdminB;

        EngineResult<ProbeAnswer> result = await RunAsync();

        result.Unavailable.ShouldBe(EngineUnavailableReason.KeyRejected);
        _bed.Provider.Requests.ShouldBeEmpty();
        _bed.Provider.KeysSeen.ShouldBeEmpty();
        (_bed.Store.Entries.ShouldHaveSingleItem().Detail.Attempts).ShouldBe((short)0);
    }

    [Fact]
    public async Task AC6_AC9_the_request_holds_the_instructions_as_system_text_and_the_input_as_delimited_data_with_the_answer_schema()
    {
        _bed.Seed(_bed.AdminA, model: EngineModelCatalogue.ClaudeSonnet55);
        _bed.Provider.Answer(Valid);

        await RunAsync();

        (List<ChatMessage> messages, ChatOptions? options) = _bed.Provider.Requests.ShouldHaveSingleItem();
        messages.Select(m => m.Role).ShouldBe([ChatRole.System, ChatRole.User], "no assistant prefill");
        messages[0].Text.ShouldBe(Task.Instructions);
        messages[0].Text.ShouldNotContain(PostingText);
        string user = messages[1].Text;
        user.ShouldStartWith("The data for this task follows as one JSON document between <data> and </data>.");
        string data = user[(user.IndexOf("<data>\n", StringComparison.Ordinal) + 7)..user.LastIndexOf("\n</data>", StringComparison.Ordinal)];
        using JsonDocument document = JsonDocument.Parse(data);
        document.RootElement.GetProperty("posting").GetString().ShouldBe(PostingText, "decoded, the data is the posting text exactly (Known traps: escaping)");
        document.RootElement.GetProperty("count").GetInt32().ShouldBe(3);
        document.RootElement.GetProperty("hint").GetString().ShouldBe("Uncertain");

        options.ShouldNotBeNull();
        options.ModelId.ShouldBe("claude-sonnet-5-5");
        (options.Temperature, options.TopP, options.TopK).ShouldBe((null, null, null), "no sampling options (Opus/Sonnet 5.5 refuse them)");
        var format = options.ResponseFormat.ShouldBeOfType<ChatResponseFormatJson>();
        format.Schema.ShouldNotBeNull();
        format.Schema.Value.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
        _bed.Provider.ModelsSeen.ShouldBe(["claude-sonnet-5-5"]);
    }

    [Fact]
    public async Task AC8_S7_the_audit_entry_holds_no_prompt_no_answer_no_key_and_not_its_last_four()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer(Valid);

        await RunAsync();

        (AuditLogEntry entry, AuditEngineDetail detail) = _bed.Store.Entries.ShouldHaveSingleItem();
        string[] texts = [JsonSerializer.Serialize(entry), JsonSerializer.Serialize(detail), entry.ToString()!, detail.ToString()!];
        foreach (string forbidden in new[] { "Backend developer", "Ayşe", "ayse@example.com", "five years", EngineTestBed.KeyA, "7Qx2", Task.Instructions })
        {
            texts.ShouldAllBe(t => !t.Contains(forbidden, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task AC7_BR01_an_unavailable_engine_changes_nothing_but_the_audit_log()
    {
        EngineProviderSetup setup = _bed.Seed(_bed.AdminA);
        string before = $"{setup.Model}|{setup.ProtectedKey}|{setup.LastTestOutcome}|{setup.UpdatedAt:O}";
        _bed.Provider.Fail(EngineUnavailableReason.Unreachable);

        await RunAsync();

        $"{setup.Model}|{setup.ProtectedKey}|{setup.LastTestOutcome}|{setup.UpdatedAt:O}".ShouldBe(before);
        _bed.Store.Saves.ShouldBe(1, "one save: the audit entry");
    }

    [Fact]
    public async Task S0014_AC9_B85_a_call_inside_an_open_transaction_is_refused_before_anything_happens()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer(Valid);

        await _bed.Store.InTransactionAsync(
            async _ =>
            {
                await Should.ThrowAsync<InvalidOperationException>(() => RunAsync());
                return 0;
            },
            EngineTestBed.Ct);

        _bed.Provider.Requests.ShouldBeEmpty("no provider call while a transaction is open");
        _bed.Provider.KeysSeen.ShouldBeEmpty();
        _bed.Store.Entries.ShouldBeEmpty("a refused call is a programming error, not an engine call");
        _bed.Store.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task S0014_AC9_B85_a_call_with_unsaved_changes_pending_is_refused_before_anything_happens()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer(Valid);
        var other = ProviderApiKey.FromEntered(EngineTestBed.KeyB);
        Guid tenantB = _bed.AdminB.TenantId!.Value;
        _bed.Store.Add(EngineProviderSetup.Create(tenantB, EngineProvider.Anthropic, EngineModelCatalogue.ClaudeOpus55, _bed.Protector.Protect(other, tenantB), other.LastFour, _bed.Time.GetUtcNow(), _bed.AdminB.UserId!.Value));

        await Should.ThrowAsync<InvalidOperationException>(() => RunAsync());

        _bed.Provider.Requests.ShouldBeEmpty("no provider call while a change is pending");
        _bed.Store.Entries.ShouldBeEmpty();
        _bed.Store.Saves.ShouldBe(0, "the gateway never saves a caller's unsaved change with its audit entry");
    }

    /// <summary>Review round 1, I-4: an ambient <c>System.Transactions</c> transaction is a transaction too.</summary>
    [Fact]
    public async Task S0014_AC9_B85_a_call_inside_an_ambient_transaction_scope_is_refused_before_anything_happens()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer(Valid);

        using (new System.Transactions.TransactionScope(System.Transactions.TransactionScopeAsyncFlowOption.Enabled))
        {
            await Should.ThrowAsync<InvalidOperationException>(() => RunAsync());
        }

        _bed.Provider.Requests.ShouldBeEmpty("no provider call inside an ambient transaction");
        _bed.Store.Entries.ShouldBeEmpty();
        _bed.Store.Saves.ShouldBe(0);
    }

    /// <summary>
    /// Review round 1, M-1: an answer stopped at the output limit is cut off, not merely malformed. Asking again
    /// spends the same limit on the same input, so the call ends at once as <i>Engine unavailable</i> (invalid
    /// answer) with one audit entry — even when the cut-off text happens to parse.
    /// </summary>
    [Theory]
    [InlineData("""{"label":"Backend","verdict":"met","quotes":["five""")]
    [InlineData(Valid)]
    public async Task S0014_M1_an_answer_stopped_at_the_output_limit_ends_the_call_as_invalid_answer_without_a_re_ask(string cutOff)
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.AnswerCutOff(cutOff);
        _bed.Provider.Answer(Valid);

        EngineResult<ProbeAnswer> result = await RunAsync();

        (result.IsAnswered, result.Value, result.Unavailable).ShouldBe((false, null, EngineUnavailableReason.InvalidAnswer));
        _bed.Provider.Requests.Count.ShouldBe(1, "no re-ask after a cut-off answer");
        _bed.Provider.Answers.Count.ShouldBe(1);
        AuditEngineDetail detail = _bed.Store.Entries.ShouldHaveSingleItem().Detail;
        (detail.Outcome, detail.Attempts).ShouldBe((EngineOutcome.InvalidAnswer, (short)1));
    }

    [Fact]
    public async Task S0014_M1_a_cut_off_answer_after_an_invalid_one_ends_the_call_on_the_second_attempt()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer("prose");
        _bed.Provider.AnswerCutOff("""{"label":""");
        _bed.Provider.Answer(Valid);

        EngineResult<ProbeAnswer> result = await RunAsync();

        result.Unavailable.ShouldBe(EngineUnavailableReason.InvalidAnswer);
        _bed.Provider.Requests.Count.ShouldBe(2);
        _bed.Store.Entries.ShouldHaveSingleItem().Detail.Attempts.ShouldBe((short)2);
    }

    [Fact]
    public async Task S0014_M1_a_task_without_an_effort_sends_none_and_the_default_output_limit()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer(Valid);

        await RunAsync();

        ChatOptions options = _bed.Provider.Requests.ShouldHaveSingleItem().Options.ShouldNotBeNull();
        options.MaxOutputTokens.ShouldBe(16000);
        options.Reasoning.ShouldBeNull();
    }

    [Theory]
    [InlineData(EngineEffort.Low, ReasoningEffort.Low)]
    [InlineData(EngineEffort.Medium, ReasoningEffort.Medium)]
    [InlineData(EngineEffort.High, ReasoningEffort.High)]
    public async Task S0014_M1_a_task_s_effort_reaches_the_provider_as_its_reasoning_effort(EngineEffort effort, ReasoningEffort expected)
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Answer(Valid);
        var task = new EngineTask<ProbeInput, ProbeAnswer>(EnginePurpose.ConnectionTest, "Answer in the given shape.", "probe-1") { Effort = effort };

        await _bed.Gateway.RunAsync(task, Input, EngineTestBed.Ct);

        _bed.Provider.Requests.ShouldHaveSingleItem().Options.ShouldNotBeNull().Reasoning.ShouldNotBeNull().Effort.ShouldBe(expected);
    }

    [Fact]
    public async Task S0014_an_answer_carries_the_model_and_engine_version_of_the_call_that_gave_it()
    {
        _bed.Seed(_bed.AdminA, model: EngineModelCatalogue.ClaudeSonnet55);
        _bed.Provider.Answer(Valid);

        EngineResult<ProbeAnswer> result = await RunAsync();

        (result.Model, result.EngineVersion).ShouldBe(("claude-sonnet-5-5", "1.4.0+0123abc/probe-1"));
        _bed.Store.Entries.ShouldHaveSingleItem().Detail.EngineVersion.ShouldBe(result.EngineVersion, "the stamp is the audited call's");
    }

    [Fact]
    public async Task S0014_an_unavailable_engine_carries_no_model_and_no_engine_version()
    {
        _bed.Seed(_bed.AdminA);
        _bed.Provider.Fail(EngineUnavailableReason.RateLimited);

        EngineResult<ProbeAnswer> result = await RunAsync();

        (result.Model, result.EngineVersion, result.Value).ShouldBe((null, null, null));
    }

    public enum ProbeVerdict
    {
        Met,
        NotMet,
        Uncertain,
    }

    public sealed record ProbeInput(PromptText Posting, int Count, ProbeVerdict Hint) : IPromptInput;

    public sealed record ProbeAnswer(string Label, ProbeVerdict Verdict, IReadOnlyList<string> Quotes);

    private sealed class ProbeAnswerComparer : IEqualityComparer<ProbeAnswer>
    {
        public bool Equals(ProbeAnswer? x, ProbeAnswer? y) =>
            x is not null && y is not null && x.Label == y.Label && x.Verdict == y.Verdict && x.Quotes.SequenceEqual(y.Quotes);

        public int GetHashCode(ProbeAnswer obj) => obj.Label.GetHashCode(StringComparison.Ordinal);
    }
}
