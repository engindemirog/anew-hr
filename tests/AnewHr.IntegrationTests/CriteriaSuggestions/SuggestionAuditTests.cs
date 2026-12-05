using System.Net;
using AnewHr.Application.Common.Engine;
using AnewHr.Domain.Audit;
using AnewHr.Domain.Engine;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.CriteriaSuggestions;

/// <summary>
/// Spec 0014, AC-9 on PostgreSQL: every request that reaches the gateway appends exactly one engine entry with purpose
/// <i>Criteria suggestion</i> (answered, unavailable or cancelled); refused requests record nothing; answers,
/// suggestions and decisions are append-only by spec 0011's trigger pattern, which refuses even the owner; the database
/// keeps a decision's shape. The engine is called with no transaction open (B-85).
/// </summary>
[Trait("Category", "Integration")]
public sealed class SuggestionAuditTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => SuggestionInstall.Ct;

    [Fact]
    public async Task S0014_AC9_each_call_that_reaches_the_gateway_appends_one_entry_answered_or_unavailable_and_a_refusal_none()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid open = await install.Positions.InStatusAsync(sena, Domain.Recruiting.PositionStatus.Open);

        await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        install.Provider.Script.Enqueue(EngineUnavailableReason.Unreachable);
        (await install.SuggestAsync(sena, id)).Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await install.SuggestAsync(sena, open)).Status.ShouldBe(HttpStatusCode.Conflict);
        (await install.SuggestAsync(await install.TokenAsync("hilal@acme.test"), id)).Status.ShouldBe(HttpStatusCode.Forbidden);

        List<AuditEngineDetail> calls = await install.EngineCallsAsync();
        calls.Select(c => (c.Purpose, c.Outcome)).ShouldBe(
        [
            ((EnginePurpose?)EnginePurpose.CriteriaSuggestion, (EngineOutcome?)EngineOutcome.Succeeded),
            (EnginePurpose.CriteriaSuggestion, EngineOutcome.Unreachable),
        ]);
        calls.ShouldAllBe(c => c.EngineVersion!.EndsWith("/criteria-suggestion-1", StringComparison.Ordinal) && c.Model == "claude-opus-5-5");
        CriteriaSuggestionRunOf(await install.RunsAsync()).EngineVersion.ShouldBe(calls[0].EngineVersion);
    }

    private static Domain.Recruiting.CriteriaSuggestionRun CriteriaSuggestionRunOf(List<Domain.Recruiting.CriteriaSuggestionRun> runs) => runs.Single();

    [Fact]
    public async Task S0014_AC9_a_request_abandoned_while_the_engine_works_is_recorded_once_as_cancelled_and_stores_nothing()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        var calling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        install.Provider.DuringCall = async token =>
        {
            calling.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        };
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        Task<ApiResult> asking = install.SuggestAsync(sena, id, leaving.Token);
        await calling.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        await leaving.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => asking);

        List<AuditEngineDetail> calls = [];
        for (int attempt = 0; attempt < 100 && calls.Count == 0; attempt++)
        {
            calls = await install.EngineCallsAsync();
            if (calls.Count == 0)
            {
                await Task.Delay(100, Ct);
            }
        }

        calls.Single().Outcome.ShouldBe(EngineOutcome.Cancelled);
        (await install.RunsAsync()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("criteria_suggestion_runs", "UPDATE criteria_suggestion_runs SET set_aside_count = 5")]
    [InlineData("criteria_suggestion_runs", "DELETE FROM criteria_suggestion_runs")]
    [InlineData("criteria_suggestion_runs", "TRUNCATE criteria_suggestion_runs CASCADE")]
    [InlineData("criteria_suggestions", "UPDATE criteria_suggestions SET text = 'Rewritten'")]
    [InlineData("criteria_suggestions", "DELETE FROM criteria_suggestions")]
    [InlineData("criteria_suggestions", "TRUNCATE criteria_suggestions CASCADE")]
    [InlineData("criteria_suggestion_decisions", "UPDATE criteria_suggestion_decisions SET kind = 'Accepted'")]
    [InlineData("criteria_suggestion_decisions", "DELETE FROM criteria_suggestion_decisions")]
    [InlineData("criteria_suggestion_decisions", "TRUNCATE criteria_suggestion_decisions")]
    public async Task S0014_AC9_the_database_refuses_even_the_owner_changing_or_removing_answers_suggestions_and_decisions(string table, string statement)
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        (await install.DismissAsync(sena, id, pending[0])).Status.ShouldBe(HttpStatusCode.OK);

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => install.AsOwnerAsync(statement));

        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        refused.MessageText.ShouldBe($"{table} is append-only");
        (await install.RunsAsync()).Single().Suggestions.Count.ShouldBe(3);
        (await install.DecisionsAsync()).Single().Kind.ShouldBe(Domain.Recruiting.SuggestionDecisionKind.Dismissed);
    }

    [Fact]
    public async Task S0014_AC9_the_append_only_triggers_follow_spec_0011_s_naming()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());

        foreach (string table in new[] { "criteria_suggestion_runs", "criteria_suggestions", "criteria_suggestion_decisions" })
        {
            List<string> triggers = await TestTenants.QueryAsync(install.Factory, c => c.Database
                .SqlQuery<string>($"SELECT tgname AS \"Value\" FROM pg_trigger WHERE tgrelid = {table}::regclass AND NOT tgisinternal ORDER BY tgname")
                .ToListAsync(Ct));
            triggers.ShouldBe([$"{table}_append_only", $"{table}_no_truncate"]);
        }
    }

    [Fact]
    public async Task S0014_AC9_the_database_keeps_a_decision_s_shape_a_dismissal_names_no_criterion_and_an_acceptance_one()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        (await install.AcceptAsync(sena, id, pending[0], await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);
        Guid criterion = (await install.StoredCriteriaAsync(id)).Single().Id;
        Guid actor = install.Specialist.Id;
        string tenant = install.AcmeId.ToString();

        string[] statements =
        [
            $"INSERT INTO criteria_suggestion_decisions (suggestion_id, tenant_id, kind, actor_user_id, decided_at, criterion_id) VALUES ('{pending[1]}', '{tenant}', 'Dismissed', '{actor}', now(), '{criterion}')",
            $"INSERT INTO criteria_suggestion_decisions (suggestion_id, tenant_id, kind, actor_user_id, decided_at, criterion_id) VALUES ('{pending[1]}', '{tenant}', 'Accepted', '{actor}', now(), NULL)",
            $"INSERT INTO criteria_suggestion_decisions (suggestion_id, tenant_id, kind, actor_user_id, decided_at, criterion_id) VALUES ('{pending[1]}', '{tenant}', 'Undone', '{actor}', now(), NULL)",
            $"INSERT INTO criteria_suggestion_decisions (suggestion_id, tenant_id, kind, actor_user_id, decided_at, criterion_id) VALUES ('{pending[0]}', '{tenant}', 'Dismissed', '{actor}', now(), NULL)",
        ];
        foreach (string statement in statements)
        {
            PostgresException refused = await Should.ThrowAsync<PostgresException>(() => install.AsOwnerAsync(statement));
            refused.SqlState.ShouldBeOneOf(PostgresErrorCodes.CheckViolation, PostgresErrorCodes.UniqueViolation);
        }

        (await install.DecisionsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task S0014_AC9_a_second_criterion_cannot_name_the_same_suggestion()
    {
        await using SuggestionInstall install = await SuggestionInstall.CreateAsync(postgres.NewInstallation());
        string sena = await install.TokenAsync("sena@acme.test");
        Guid id = await install.DraftAsync(sena);
        Guid[] pending = await install.SuggestedAsync(sena, id, SuggestionInstall.Typical);
        (await install.AcceptAsync(sena, id, pending[0], await install.Positions.VersionAsync(sena, id))).Status.ShouldBe(HttpStatusCode.OK);
        Guid other = (await install.Positions.WithCriteriaAsync(sena, id, "Second"))[1];

        PostgresException refused = await Should.ThrowAsync<PostgresException>(() => install.AsOwnerAsync($"UPDATE criteria SET suggestion_id = '{pending[0]}' WHERE id = '{other}'"));

        refused.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }
}
