using AnewHr.Domain.Audit;
using AnewHr.Domain.CandidateEngine;
using AnewHr.Domain.Engine;
using AnewHr.Domain.Identity;
using AnewHr.Domain.Integrations;
using AnewHr.Domain.Recruiting;
using AnewHr.IntegrationTests.Candidates;
using AnewHr.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace AnewHr.IntegrationTests.Database;

/// <summary>
/// Spec 0012, AC-1 to AC-4 (ADR-0003): on an installation migrated by the owner identity and used by the product,
/// the application identity is who the product connects as, it cannot change the structure of any table, it can
/// only read and add on the append-only tables, and it owns nothing and holds no role attribute. Every refusal is
/// asserted against the real database, with the catalog and the rows compared before and after.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AppIdentityRightsTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = CandidatePersistenceTests.Now;

    /// <summary>
    /// The five change-record tables (specs 0005–0010), spec 0011's audit log, spec 0013's engine details and spec 0014's
    /// suggestion answers, suggestions and decisions, spec 0015's CV records, and spec 0016's assessments, rows, human verdicts
    /// and notes (its evidence table is ordinary: it is deleted with the CV it came from), and spec 0018's runs, suggestions,
    /// decisions, kit questions, removals, scorecards, findings and notes (its suggestion texts table is ordinary, as 0016's evidence),
    /// and spec 0021's export details, and spec 0022's import details, and spec 0023's key change and call records (the
    /// keys table itself is ordinary: revoking updates it), and spec 0024's endpoint change records, events and attempt
    /// records (its endpoints and delivery queue are ordinary: they are worked).
    /// </summary>
    private static readonly string[] AppendOnlyTables =
    [
        "user_change_records", "position_change_records", "criterion_change_records", "candidate_change_records",
        "application_change_records", "audit_log_entries", "audit_rationales", "audit_engine_details",
        "criteria_suggestion_runs", "criteria_suggestions", "criteria_suggestion_decisions", "candidate_cv_records",
        "match_assessments", "match_assessment_rows", "match_human_verdicts", "match_human_verdict_notes",
        "interview_question_runs", "interview_question_suggestions", "interview_question_decisions", "interview_kit_questions",
        "interview_kit_question_removals", "interview_scorecards", "interview_scorecard_findings", "interview_scorecard_notes",
        "audit_export_details", "audit_import_details", "integration_key_change_records", "integration_call_records",
        "webhook_endpoint_change_records", "webhook_events", "webhook_attempt_records",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Every relation of the schema with its owner, columns and rights, every trigger with its state, and every table's row count.</summary>
    private const string StateSql =
        """
        SELECT string_agg(x, E'\n' ORDER BY x) FROM (
            SELECT 'rel ' || c.relname || ' ' || c.relkind::text || ' ' || c.relowner::regrole::text || ' ' || c.relnatts::text || ' ' || coalesce(c.relacl::text, '-')
            FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace
            UNION ALL
            SELECT 'trg ' || c.relname || ' ' || t.tgname || ' ' || t.tgenabled::text
            FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid WHERE c.relnamespace = 'public'::regnamespace AND NOT t.tgisinternal
            UNION ALL
            SELECT 'rows ' || c.relname || ' ' || (xpath('/row/n/text()', query_to_xml(format('SELECT count(*) AS n FROM public.%I', c.relname), false, true, '')))[1]::text
            FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r'
        ) s(x)
        """;

    private static async Task<string> StateAsync(string connectionString) =>
        (await TestIdentities.ReadAsync(TestIdentities.OwnerOf(connectionString), StateSql)).Single();

    private static async Task<List<string>> TablesAsync(string connectionString) =>
        await TestIdentities.ReadAsync(
            TestIdentities.OwnerOf(connectionString),
            "SELECT relname FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relkind IN ('r', 'p') ORDER BY relname");

    /// <summary>Runs each statement on one connection of the given identity and returns each one's error.</summary>
    private static async Task<List<(string Sql, PostgresException? Error)>> TryEachAsync(string connectionString, IEnumerable<string> statements)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        List<(string, PostgresException?)> results = [];
        foreach (string sql in statements)
        {
            try
            {
                await using var command = new NpgsqlCommand(sql, connection);
                await command.ExecuteNonQueryAsync(Ct);
                results.Add((sql, null));
            }
            catch (PostgresException error)
            {
                results.Add((sql, error));
            }
        }

        return results;
    }

    /// <summary>
    /// One row in every append-only table, each added by the application identity through the product's context;
    /// the audit log holds four (an application decision, the engine set-up change the engine details belong to, the
    /// export the export details belong to — spec 0021 — and the import the import details belong to — spec 0022).
    /// </summary>
    private static async Task SeedEveryAppendOnlyTableAsync(PersistenceBed bed)
    {
        User admin = bed.Administrator;
        Candidate candidate = CandidatePersistenceTests.NewCandidate(bed, 1);
        Position open = Position.Create(Guid.CreateVersion7(), admin.TenantId, 2026, 1, "Open position", "Engineering", null, "We are hiring.", admin.Id, Now);
        open.Open(Now);
        Position draft = Position.Create(Guid.CreateVersion7(), admin.TenantId, 2026, 2, "Draft position", "Engineering", null, "Soon.", admin.Id, Now);
        var criterionChange = draft.AddCriterion(Guid.CreateVersion7(), "A", CriterionType.Required, "CV", Now);
        var application = JobApplication.Create(Guid.CreateVersion7(), admin.TenantId, candidate.Id, open.Id, admin.Id, Now);
        await bed.StoreAsync(candidate, open, draft, application);

        AuditLogEntry entry = AuditLogEntry.ForApplication(Guid.CreateVersion7(), admin.Id, application, candidate.BusinessId, application.Move(ApplicationStage.Interview, MoveReason.MeetsMustHaves, Now));
        await bed.StoreAsync(
            new UserChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, admin.Id, UserChangeKind.RoleChanged, Now, Role.Admin, Role.Admin),
            new PositionChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, open.Id, PositionChangeKind.Created, Now, null, PositionStatus.Draft),
            new CriterionChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, draft.Id, criterionChange, Now),
            new CandidateChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, candidate.Id, CandidateChangeKind.Created, Now, null, ConsentStatus.Given),
            new ApplicationChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, application.Id, candidate.Id, open.Id, ApplicationChangeKind.Created, Now, ApplicationStage.Screening),
            entry,
            new AuditRationale(entry.Id, entry.TenantId, "Rationale written by a person."));

        AuditLogEntry engineEntry = AuditLogEntry.ForEngine(Guid.CreateVersion7(), admin.TenantId, admin.Id, AuditAction.EngineProviderSaved, Now);
        await bed.StoreAsync(engineEntry, AuditEngineDetail.ForSetupChange(engineEntry, EngineProvider.Anthropic, "claude-opus-5-5"));

        // Spec 0021: one export of the open position with its counts.
        AuditLogEntry exportEntry = AuditLogEntry.ForExport(Guid.CreateVersion7(), admin.TenantId, admin.Id, open.Id, Now);
        await bed.StoreAsync(exportEntry, new AuditExportDetail(exportEntry, 1, 0));

        // Spec 0022: one import into the open position with its count.
        AuditLogEntry importEntry = AuditLogEntry.ForImport(Guid.CreateVersion7(), admin.TenantId, admin.Id, open.Id, Now);
        await bed.StoreAsync(importEntry, new AuditImportDetail(importEntry, 1));

        // Spec 0014: one answer with one suggestion (on the draft: "Soon." is its posting) and one decision on it.
        CriteriaSuggestionRun run = CriteriaSuggestionRun.FromAnswer(
            Guid.CreateVersion7(), draft, admin.Id, Now, "claude-opus-5-5", "1.0.0/criteria-suggestion-1", [new SuggestedCriterion("Starts soon", CriterionType.Preferred, "Interview", "Soon.")], Guid.CreateVersion7);
        await bed.StoreAsync(run);
        await bed.StoreAsync(SuggestionDecision.Dismiss(run.Suggestions.Single(), admin.Id, Now));

        // Spec 0015: one CV record (the record holds no file and no text; the CV row itself is an ordinary table).
        await bed.StoreAsync(new CandidateCvRecord(
            Guid.CreateVersion7(), admin.TenantId, admin.Id, candidate.Id, Guid.CreateVersion7(), CandidateCvRecordKind.Uploaded, CvArrival.Upload, CvFormat.Pdf, CvTextState.TextRead, Now));

        // Spec 0016: one assessment with one row (no words: those are sealed in the ordinary evidence table), one human
        // verdict on it and its note.
        var assessment = MatchAssessment.Create(Guid.CreateVersion7(), admin.TenantId, application.Id, Guid.CreateVersion7(), 1, "claude-opus-5-5", "1.0.0/match-1", "en", admin.Id, Now);
        Guid criterionId = draft.Criteria.Single().Id;
        assessment.AddRow(criterionId, MatchVerdict.Met, 1, 0);
        await bed.StoreAsync(assessment);
        var verdict = new HumanVerdict(Guid.CreateVersion7(), admin.TenantId, assessment.Id, criterionId, MatchVerdict.Uncertain, admin.Id, Now);
        await bed.StoreAsync(verdict, new HumanVerdictNote(verdict.Id, admin.TenantId, "Note written by a person."));

        // Spec 0018: one answer with one suggestion (its words are sealed in the ordinary texts table), the question it was
        // accepted as, the decision and the removal, one scorecard with one finding and its note.
        var kitRun = InterviewQuestionRun.Create(
            Guid.CreateVersion7(), admin.TenantId, application.Id, assessment.Id, assessment.CvId, "claude-opus-5-5", "1.0.0/kit-1", "en", 0, 0, admin.Id, Now);
        var suggestion = new InterviewQuestionSuggestion(Guid.CreateVersion7(), admin.TenantId, kitRun.Id, criterionId, 1);
        await bed.StoreAsync(kitRun);
        await bed.StoreAsync(suggestion);
        var kitQuestion = new InterviewKitQuestion(
            Guid.CreateVersion7(), admin.TenantId, application.Id, criterionId, KitQuestionOrigin.EngineAccepted, suggestion.Id, "Question written for the interview?", "What to listen for in the answer.", admin.Id, Now);
        await bed.StoreAsync(kitQuestion);
        await bed.StoreAsync(
            new InterviewQuestionDecision(suggestion.Id, admin.TenantId, InterviewQuestionDecisionKind.Accepted, kitQuestion.Id, admin.Id, Now),
            new InterviewKitQuestionRemoval(kitQuestion.Id, admin.TenantId, admin.Id, Now));
        var scorecard = new InterviewScorecard(Guid.CreateVersion7(), admin.TenantId, application.Id, admin.Id, DateOnly.FromDateTime(Now.UtcDateTime), null, Now);
        await bed.StoreAsync(scorecard);
        await bed.StoreAsync(new ScorecardFinding(scorecard.Id, admin.TenantId, criterionId, 1, InterviewFinding.Met));
        await bed.StoreAsync(new ScorecardNote(scorecard.Id, admin.TenantId, criterionId, "Note written by a person."));

        // Spec 0023: one key (an ordinary table), its creation record and one answered call.
        var key = new IntegrationKey(Guid.CreateVersion7(), admin.TenantId, "ABCDEFGHJK01", new byte[32], "Reporting warehouse", true, false, admin.Id, Now, Now.AddDays(90));
        await bed.StoreAsync(key);
        await bed.StoreAsync(
            new IntegrationKeyChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, key.Id, IntegrationKeyChangeKind.Created, Now),
            new IntegrationCallRecord(Guid.CreateVersion7(), admin.TenantId, key.Id, Now, IntegrationList.Positions, null, 0));

        // Spec 0024: one endpoint and one delivery (ordinary tables), the endpoint's registration record, one event and one attempt.
        var endpoint = new WebhookEndpoint(Guid.CreateVersion7(), admin.TenantId, "Warehouse", "https://hooks.example.test/in", true, true, "w1.c2VhbGVk", admin.Id, Now);
        var webhookEvent = WebhookEvent.ApplicationCreated(Guid.CreateVersion7(), admin.TenantId, Now, open.BusinessId, candidate.BusinessId, ApplicationStage.Screening);
        var delivery = new WebhookDelivery(Guid.CreateVersion7(), admin.TenantId, webhookEvent.Id, endpoint.Id, Now);
        await bed.StoreAsync(endpoint, webhookEvent);
        await bed.StoreAsync(delivery);
        await bed.StoreAsync(
            new WebhookEndpointChangeRecord(Guid.CreateVersion7(), admin.TenantId, admin.Id, endpoint.Id, WebhookEndpointChangeKind.Registered, Now),
            new WebhookAttemptRecord(Guid.CreateVersion7(), admin.TenantId, delivery.Id, endpoint.Id, Now, WebhookOutcome.Delivered, 200, 10));
    }

    [Fact]
    public async Task AC1_the_product_connects_as_the_application_identity()
    {
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(postgres.NewInstallation());

        // The product's own context, from the running host's services.
        string user = await TestTenants.QueryAsync(bed.Factory, c => c.Database.SqlQueryRaw<string>("SELECT current_user::text AS \"Value\"").SingleAsync(Ct));

        user.ShouldBe(TestIdentities.App);
        user.ShouldNotBe(TestIdentities.Owner);
    }

    [Fact]
    public async Task AC2_the_application_identity_cannot_change_structure()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        await SeedEveryAppendOnlyTableAsync(bed);
        List<string> tables = await TablesAsync(connectionString);
        tables.ShouldContain("__EFMigrationsHistory");
        tables.ShouldContain("audit_log_entries");
        tables.Count.ShouldBeGreaterThan(20);
        string before = await StateAsync(connectionString);

        IEnumerable<string> statements = tables.SelectMany(table => new[]
        {
            $"ALTER TABLE public.\"{table}\" DISABLE TRIGGER ALL",
            $"ALTER TABLE public.\"{table}\" ADD COLUMN smuggled int",
            $"DROP TABLE public.\"{table}\" CASCADE",
            $"TRUNCATE public.\"{table}\" CASCADE",
            $"ALTER TABLE public.\"{table}\" OWNER TO {TestIdentities.App}",
            $"CREATE TRIGGER smuggled BEFORE INSERT ON public.\"{table}\" FOR EACH ROW EXECUTE FUNCTION refuse_audit_log_entry_rewrite()",
        }).Append("CREATE TABLE public.smuggled (id int)");
        List<(string Sql, PostgresException? Error)> results = await TryEachAsync(connectionString, statements);

        results.Count.ShouldBe((tables.Count * 6) + 1);
        results.Where(r => r.Error?.SqlState != PostgresErrorCodes.InsufficientPrivilege).Select(r => r.Sql).ShouldBeEmpty();
        results.ShouldAllBe(r => r.Error!.MessageText.StartsWith("permission denied for ") || r.Error!.MessageText.StartsWith("must be owner of "));
        (await StateAsync(connectionString)).ShouldBe(before);
    }

    [Fact]
    public async Task AC3_append_only_tables_take_only_reads_and_inserts()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);

        // Adding: one row in each, written by the application identity.
        await SeedEveryAppendOnlyTableAsync(bed);

        // Every table carrying the append-only trigger, so a later one cannot be missed here.
        (await TestIdentities.ReadAsync(
                TestIdentities.OwnerOf(connectionString),
                "SELECT c.relname FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid WHERE c.relnamespace = 'public'::regnamespace AND NOT t.tgisinternal AND t.tgname = c.relname || '_append_only'"))
            .ShouldBe(AppendOnlyTables, ignoreOrder: true);
        string before = await StateAsync(connectionString);

        // Reading: each table's row is there for the application identity.
        foreach (string table in AppendOnlyTables)
        {
            (await TestIdentities.ReadAsync(connectionString, $"SELECT count(*) FROM {table}")).ShouldBe([table == "audit_log_entries" ? "4" : "1"], table);
        }

        string[] Rewrites(string table) => [$"UPDATE {table} SET tenant_id = tenant_id", $"DELETE FROM {table}", $"TRUNCATE {table} CASCADE"];

        // As the application identity: refused for lack of rights, before any trigger runs.
        foreach ((string sql, PostgresException? error) in await TryEachAsync(connectionString, AppendOnlyTables.SelectMany(Rewrites)))
        {
            error.ShouldNotBeNull(sql);
            error.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, sql);
            error.MessageText.ShouldStartWith("permission denied for table ", customMessage: sql);
        }

        // As the owner identity, which holds every right: the trigger still refuses, with its own message.
        foreach (string table in AppendOnlyTables)
        {
            foreach ((string sql, PostgresException? error) in await TryEachAsync(TestIdentities.OwnerOf(connectionString), Rewrites(table)))
            {
                error.ShouldNotBeNull(sql);
                error.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, sql);
                error.MessageText.ShouldBe($"{table} is append-only", sql);
            }
        }

        (await StateAsync(connectionString)).ShouldBe(before);
    }

    [Fact]
    public async Task AC4_the_application_identity_owns_nothing_and_has_no_role_attributes()
    {
        string connectionString = postgres.NewInstallation();
        await using PersistenceBed bed = await PersistenceBed.InstallAsync(connectionString);
        await SeedEveryAppendOnlyTableAsync(bed);
        string admin = TestIdentities.AdminOf(connectionString);
        const string App = TestIdentities.App;

        (await TestIdentities.ReadAsync(admin, $"SELECT concat_ws(' ', rolsuper, rolcreatedb, rolcreaterole, rolreplication, rolbypassrls) FROM pg_roles WHERE rolname = '{App}'"))
            .ShouldBe(["f f f f f"]);
        (await TestIdentities.ReadAsync(admin, $"SELECT count(*) FROM pg_auth_members WHERE member = '{App}'::regrole")).ShouldBe(["0"]);
        (await TestIdentities.ReadAsync(
                admin,
                $"""
                SELECT (SELECT count(*) FROM pg_class WHERE relowner = '{App}'::regrole)
                     + (SELECT count(*) FROM pg_namespace WHERE nspowner = '{App}'::regrole)
                     + (SELECT count(*) FROM pg_proc WHERE proowner = '{App}'::regrole)
                     + (SELECT count(*) FROM pg_type WHERE typowner = '{App}'::regrole)
                     + (SELECT count(*) FROM pg_database WHERE datdba = '{App}'::regrole)
                """))
            .ShouldBe(["0"]);
        (await TestIdentities.ReadAsync(
                admin,
                $"""
                SELECT count(*) FROM pg_class c, unnest(ARRAY['TRUNCATE', 'REFERENCES', 'TRIGGER']) AS p(privilege)
                WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p', 'v', 'm')
                  AND has_table_privilege('{App}', c.oid, p.privilege)
                """))
            .ShouldBe(["0"]);
        (await TestIdentities.ReadAsync(admin, $"SELECT has_schema_privilege('{App}', 'public', 'CREATE') OR has_database_privilege('{App}', current_database(), 'CREATE')"))
            .ShouldBe(["False"]);
    }
}
