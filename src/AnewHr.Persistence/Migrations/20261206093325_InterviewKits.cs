using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InterviewKits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details");

            migrationBuilder.CreateTable(
                name: "interview_question_claims",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_question_claims", x => new { x.tenant_id, x.application_id });
                    table.ForeignKey(
                        name: "fk_interview_question_claims_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_claims_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_question_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assessment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cv_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    engine_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    language = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    set_aside_by_rules = table.Column<int>(type: "integer", nullable: false),
                    set_aside_protected = table.Column<int>(type: "integer", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_question_runs", x => x.id);
                    table.CheckConstraint("ck_interview_question_runs_engine_version", "engine_version ~ '^[0-9A-Za-z.+_-]{1,96}/[0-9A-Za-z.-]{1,31}$'");
                    table.CheckConstraint("ck_interview_question_runs_language", "language ~ '^[a-z]{2,3}(-[A-Z][a-z]{3})?(-([A-Z]{2}|[0-9]{3}))?$'");
                    table.CheckConstraint("ck_interview_question_runs_model", "model ~ '^[a-z0-9][a-z0-9.-]{0,63}$'");
                    table.CheckConstraint("ck_interview_question_runs_set_aside", "set_aside_by_rules >= 0 AND set_aside_protected >= 0");
                    table.ForeignKey(
                        name: "fk_interview_question_runs_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_runs_match_assessments_assessment_id",
                        column: x => x.assessment_id,
                        principalTable: "match_assessments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_runs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_runs_users_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_scorecards",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interview_date = table.Column<DateOnly>(type: "date", nullable: false),
                    replaces_id = table.Column<Guid>(type: "uuid", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_scorecards", x => x.id);
                    table.ForeignKey(
                        name: "fk_interview_scorecards_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_scorecards_interview_scorecards_replaces_id",
                        column: x => x.replaces_id,
                        principalTable: "interview_scorecards",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_scorecards_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_scorecards_users_author_user_id",
                        column: x => x.author_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_question_suggestions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_question_suggestions", x => x.id);
                    table.CheckConstraint("ck_interview_question_suggestions_place", "place BETWEEN 1 AND 30");
                    table.ForeignKey(
                        name: "fk_interview_question_suggestions_criteria_criterion_id",
                        column: x => x.criterion_id,
                        principalTable: "criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_suggestions_interview_question_runs_run_",
                        column: x => x.run_id,
                        principalTable: "interview_question_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_suggestions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_scorecard_findings",
                columns: table => new
                {
                    scorecard_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place = table.Column<short>(type: "smallint", nullable: false),
                    finding = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_scorecard_findings", x => new { x.scorecard_id, x.criterion_id });
                    table.CheckConstraint("ck_interview_scorecard_findings_finding", "finding IN ('Met','NotMet','StillUnclear','NotCovered')");
                    table.CheckConstraint("ck_interview_scorecard_findings_place", "place BETWEEN 1 AND 30");
                    table.ForeignKey(
                        name: "fk_interview_scorecard_findings_criteria_criterion_id",
                        column: x => x.criterion_id,
                        principalTable: "criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_scorecard_findings_interview_scorecards_scorecard",
                        column: x => x.scorecard_id,
                        principalTable: "interview_scorecards",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_scorecard_findings_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_kit_questions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    suggestion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    question = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    listen_for = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    added_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_kit_questions", x => x.id);
                    table.CheckConstraint("ck_interview_kit_questions_listen_for", "listen_for IS NULL OR (char_length(listen_for) BETWEEN 10 AND 300 AND listen_for = btrim(listen_for) AND strpos(listen_for, E'\\n') = 0 AND strpos(listen_for, E'\\r') = 0)");
                    table.CheckConstraint("ck_interview_kit_questions_origin", "origin IN ('EngineAccepted','EngineEdited','Human')");
                    table.CheckConstraint("ck_interview_kit_questions_question", "char_length(question) BETWEEN 10 AND 500 AND question = btrim(question) AND strpos(question, E'\\n') = 0 AND strpos(question, E'\\r') = 0");
                    table.CheckConstraint("ck_interview_kit_questions_suggestion", "(origin = 'Human') = (suggestion_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_interview_kit_questions_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_kit_questions_criteria_criterion_id",
                        column: x => x.criterion_id,
                        principalTable: "criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_kit_questions_interview_question_suggestions_sugg",
                        column: x => x.suggestion_id,
                        principalTable: "interview_question_suggestions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_kit_questions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_kit_questions_users_added_by_user_id",
                        column: x => x.added_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_question_suggestion_texts",
                columns: table => new
                {
                    suggestion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cv_id = table.Column<Guid>(type: "uuid", nullable: false),
                    @sealed = table.Column<byte[]>(name: "sealed", type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_question_suggestion_texts", x => x.suggestion_id);
                    table.ForeignKey(
                        name: "fk_interview_question_suggestion_texts_candidate_cvs_cv_id",
                        column: x => x.cv_id,
                        principalTable: "candidate_cvs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_interview_question_suggestion_texts_interview_question_sugg",
                        column: x => x.suggestion_id,
                        principalTable: "interview_question_suggestions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_suggestion_texts_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_scorecard_notes",
                columns: table => new
                {
                    scorecard_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_scorecard_notes", x => new { x.scorecard_id, x.criterion_id });
                    table.CheckConstraint("ck_interview_scorecard_notes_note", "char_length(note) BETWEEN 1 AND 1000 AND note = btrim(note, E' \\t\\n\\r')");
                    table.ForeignKey(
                        name: "fk_interview_scorecard_notes_interview_scorecard_findings_scor",
                        columns: x => new { x.scorecard_id, x.criterion_id },
                        principalTable: "interview_scorecard_findings",
                        principalColumns: new[] { "scorecard_id", "criterion_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_scorecard_notes_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_kit_question_removals",
                columns: table => new
                {
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_kit_question_removals", x => x.question_id);
                    table.ForeignKey(
                        name: "fk_interview_kit_question_removals_interview_kit_questions_que",
                        column: x => x.question_id,
                        principalTable: "interview_kit_questions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_kit_question_removals_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_kit_question_removals_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "interview_question_decisions",
                columns: table => new
                {
                    suggestion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    kit_question_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interview_question_decisions", x => x.suggestion_id);
                    table.CheckConstraint("ck_interview_question_decisions_kind", "kind IN ('Accepted','AcceptedWithChanges','Dismissed')");
                    table.CheckConstraint("ck_interview_question_decisions_question", "(kind = 'Dismissed') = (kit_question_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_interview_question_decisions_interview_kit_questions_kit_qu",
                        column: x => x.kit_question_id,
                        principalTable: "interview_kit_questions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_decisions_interview_question_suggestions",
                        column: x => x.suggestion_id,
                        principalTable: "interview_question_suggestions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_decisions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_interview_question_decisions_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details",
                sql: "purpose IN ('ConnectionTest','CriteriaSuggestion','MatchAssessment','InterviewQuestions')");

            migrationBuilder.CreateIndex(
                name: "ix_interview_kit_question_removals_actor_user_id",
                table: "interview_kit_question_removals",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_kit_question_removals_tenant_id",
                table: "interview_kit_question_removals",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_kit_questions_added_by_user_id",
                table: "interview_kit_questions",
                column: "added_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_kit_questions_application_id",
                table: "interview_kit_questions",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_kit_questions_criterion_id",
                table: "interview_kit_questions",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_kit_questions_sequence",
                table: "interview_kit_questions",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interview_kit_questions_suggestion_id",
                table: "interview_kit_questions",
                column: "suggestion_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interview_kit_questions_tenant_id_application_id_sequence",
                table: "interview_kit_questions",
                columns: new[] { "tenant_id", "application_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_claims_application_id",
                table: "interview_question_claims",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_decisions_actor_user_id",
                table: "interview_question_decisions",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_decisions_kit_question_id",
                table: "interview_question_decisions",
                column: "kit_question_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_decisions_tenant_id",
                table: "interview_question_decisions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_runs_application_id",
                table: "interview_question_runs",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_runs_assessment_id",
                table: "interview_question_runs",
                column: "assessment_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_runs_requested_by_user_id",
                table: "interview_question_runs",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_runs_sequence",
                table: "interview_question_runs",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_runs_tenant_id_application_id_sequence",
                table: "interview_question_runs",
                columns: new[] { "tenant_id", "application_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_suggestion_texts_cv_id",
                table: "interview_question_suggestion_texts",
                column: "cv_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_suggestion_texts_tenant_id",
                table: "interview_question_suggestion_texts",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_suggestions_criterion_id",
                table: "interview_question_suggestions",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_suggestions_run_id_place",
                table: "interview_question_suggestions",
                columns: new[] { "run_id", "place" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interview_question_suggestions_tenant_id",
                table: "interview_question_suggestions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecard_findings_criterion_id",
                table: "interview_scorecard_findings",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecard_findings_scorecard_id_place",
                table: "interview_scorecard_findings",
                columns: new[] { "scorecard_id", "place" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecard_findings_tenant_id",
                table: "interview_scorecard_findings",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecard_notes_tenant_id",
                table: "interview_scorecard_notes",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecards_application_id",
                table: "interview_scorecards",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecards_author_user_id",
                table: "interview_scorecards",
                column: "author_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecards_replaces_id",
                table: "interview_scorecards",
                column: "replaces_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecards_sequence",
                table: "interview_scorecards",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_interview_scorecards_tenant_id_application_id_sequence",
                table: "interview_scorecards",
                columns: new[] { "tenant_id", "application_id", "sequence" });

            // Spec 0018 (S6, AC-9): runs, suggestions, decisions, kit questions, removals, scorecards, findings and notes only
            // grow; the trigger names follow docs/conventions.md, Data rule 9, so the migration run limits the application identity
            // to read and add. The suggestion texts table is ordinary on purpose (plan amendment A-6): it is deleted with the CV
            // upload it came from (ON DELETE CASCADE, S3), so its trigger refuses only UPDATE and is not named _append_only.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_interview_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END;
                $$;
                CREATE TRIGGER interview_question_runs_append_only BEFORE UPDATE OR DELETE ON interview_question_runs
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_question_runs_no_truncate BEFORE TRUNCATE ON interview_question_runs
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_question_suggestions_append_only BEFORE UPDATE OR DELETE ON interview_question_suggestions
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_question_suggestions_no_truncate BEFORE TRUNCATE ON interview_question_suggestions
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_question_decisions_append_only BEFORE UPDATE OR DELETE ON interview_question_decisions
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_question_decisions_no_truncate BEFORE TRUNCATE ON interview_question_decisions
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_kit_questions_append_only BEFORE UPDATE OR DELETE ON interview_kit_questions
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_kit_questions_no_truncate BEFORE TRUNCATE ON interview_kit_questions
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_kit_question_removals_append_only BEFORE UPDATE OR DELETE ON interview_kit_question_removals
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_kit_question_removals_no_truncate BEFORE TRUNCATE ON interview_kit_question_removals
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_scorecards_append_only BEFORE UPDATE OR DELETE ON interview_scorecards
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_scorecards_no_truncate BEFORE TRUNCATE ON interview_scorecards
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_scorecard_findings_append_only BEFORE UPDATE OR DELETE ON interview_scorecard_findings
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_scorecard_findings_no_truncate BEFORE TRUNCATE ON interview_scorecard_findings
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_scorecard_notes_append_only BEFORE UPDATE OR DELETE ON interview_scorecard_notes
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_record_rewrite();
                CREATE TRIGGER interview_scorecard_notes_no_truncate BEFORE TRUNCATE ON interview_scorecard_notes
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_interview_record_rewrite();

                CREATE FUNCTION refuse_interview_text_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is never updated', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END;
                $$;
                CREATE TRIGGER interview_question_suggestion_texts_no_update BEFORE UPDATE ON interview_question_suggestion_texts
                    FOR EACH ROW EXECUTE FUNCTION refuse_interview_text_update();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back deletes every interview kit, suggestion and scorecard. It fails once an engine call with purpose
            // InterviewQuestions is on the audit log: the restored purpose CHECK refuses that row (as spec 0016's migration).
            migrationBuilder.Sql(
                """
                DROP TRIGGER interview_question_suggestion_texts_no_update ON interview_question_suggestion_texts;
                DROP FUNCTION refuse_interview_text_update();
                DROP TRIGGER interview_question_runs_no_truncate ON interview_question_runs;
                DROP TRIGGER interview_question_runs_append_only ON interview_question_runs;
                DROP TRIGGER interview_question_suggestions_no_truncate ON interview_question_suggestions;
                DROP TRIGGER interview_question_suggestions_append_only ON interview_question_suggestions;
                DROP TRIGGER interview_question_decisions_no_truncate ON interview_question_decisions;
                DROP TRIGGER interview_question_decisions_append_only ON interview_question_decisions;
                DROP TRIGGER interview_kit_questions_no_truncate ON interview_kit_questions;
                DROP TRIGGER interview_kit_questions_append_only ON interview_kit_questions;
                DROP TRIGGER interview_kit_question_removals_no_truncate ON interview_kit_question_removals;
                DROP TRIGGER interview_kit_question_removals_append_only ON interview_kit_question_removals;
                DROP TRIGGER interview_scorecards_no_truncate ON interview_scorecards;
                DROP TRIGGER interview_scorecards_append_only ON interview_scorecards;
                DROP TRIGGER interview_scorecard_findings_no_truncate ON interview_scorecard_findings;
                DROP TRIGGER interview_scorecard_findings_append_only ON interview_scorecard_findings;
                DROP TRIGGER interview_scorecard_notes_no_truncate ON interview_scorecard_notes;
                DROP TRIGGER interview_scorecard_notes_append_only ON interview_scorecard_notes;
                DROP FUNCTION refuse_interview_record_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "interview_kit_question_removals");

            migrationBuilder.DropTable(
                name: "interview_question_claims");

            migrationBuilder.DropTable(
                name: "interview_question_decisions");

            migrationBuilder.DropTable(
                name: "interview_question_suggestion_texts");

            migrationBuilder.DropTable(
                name: "interview_scorecard_notes");

            migrationBuilder.DropTable(
                name: "interview_kit_questions");

            migrationBuilder.DropTable(
                name: "interview_scorecard_findings");

            migrationBuilder.DropTable(
                name: "interview_question_suggestions");

            migrationBuilder.DropTable(
                name: "interview_scorecards");

            migrationBuilder.DropTable(
                name: "interview_question_runs");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details",
                sql: "purpose IN ('ConnectionTest','CriteriaSuggestion','MatchAssessment')");
        }
    }
}
