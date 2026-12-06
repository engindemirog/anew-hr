using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MatchAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details");

            migrationBuilder.CreateTable(
                name: "match_assessment_runs",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_match_assessment_runs", x => new { x.tenant_id, x.application_id });
                    table.ForeignKey(
                        name: "fk_match_assessment_runs_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_assessment_runs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "match_assessments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cv_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criteria_revision = table.Column<int>(type: "integer", nullable: false),
                    model = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    engine_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    explanation_language = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_match_assessments", x => x.id);
                    table.CheckConstraint("ck_match_assessments_criteria_revision", "criteria_revision >= 0");
                    table.CheckConstraint("ck_match_assessments_engine_version", "engine_version ~ '^[0-9A-Za-z.+_-]{1,96}/[0-9A-Za-z.-]{1,31}$'");
                    table.CheckConstraint("ck_match_assessments_explanation_language", "explanation_language ~ '^[a-z]{2,3}(-[A-Z][a-z]{3})?(-([A-Z]{2}|[0-9]{3}))?$'");
                    table.CheckConstraint("ck_match_assessments_model", "model ~ '^[a-z0-9][a-z0-9.-]{0,63}$'");
                    table.ForeignKey(
                        name: "fk_match_assessments_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_assessments_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_assessments_users_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "match_assessment_rows",
                columns: table => new
                {
                    assessment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place = table.Column<short>(type: "smallint", nullable: false),
                    engine_verdict = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    shown_verdict = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    passages_dropped = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_match_assessment_rows", x => new { x.assessment_id, x.criterion_id });
                    table.CheckConstraint("ck_match_assessment_rows_engine_verdict", "engine_verdict IN ('Met','NotMet','Uncertain')");
                    table.CheckConstraint("ck_match_assessment_rows_passages_dropped", "passages_dropped >= 0");
                    table.CheckConstraint("ck_match_assessment_rows_place", "place BETWEEN 1 AND 30");
                    table.CheckConstraint("ck_match_assessment_rows_shown_verdict", "shown_verdict = engine_verdict OR shown_verdict = 'Uncertain'");
                    table.ForeignKey(
                        name: "fk_match_assessment_rows_criteria_criterion_id",
                        column: x => x.criterion_id,
                        principalTable: "criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_assessment_rows_match_assessments_assessment_id",
                        column: x => x.assessment_id,
                        principalTable: "match_assessments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_assessment_rows_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "match_assessment_evidence",
                columns: table => new
                {
                    assessment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cv_id = table.Column<Guid>(type: "uuid", nullable: false),
                    @sealed = table.Column<byte[]>(name: "sealed", type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_match_assessment_evidence", x => new { x.assessment_id, x.criterion_id });
                    table.ForeignKey(
                        name: "fk_match_assessment_evidence_candidate_cvs_cv_id",
                        column: x => x.cv_id,
                        principalTable: "candidate_cvs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_match_assessment_evidence_match_assessment_rows_assessment_",
                        columns: x => new { x.assessment_id, x.criterion_id },
                        principalTable: "match_assessment_rows",
                        principalColumns: new[] { "assessment_id", "criterion_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_assessment_evidence_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "match_human_verdicts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assessment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    verdict = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_match_human_verdicts", x => x.id);
                    table.CheckConstraint("ck_match_human_verdicts_verdict", "verdict IN ('Met','NotMet','Uncertain')");
                    table.ForeignKey(
                        name: "fk_match_human_verdicts_match_assessment_rows_assessment_id_cr",
                        columns: x => new { x.assessment_id, x.criterion_id },
                        principalTable: "match_assessment_rows",
                        principalColumns: new[] { "assessment_id", "criterion_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_human_verdicts_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_human_verdicts_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "match_human_verdict_notes",
                columns: table => new
                {
                    verdict_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_match_human_verdict_notes", x => x.verdict_id);
                    table.CheckConstraint("ck_match_human_verdict_notes_note", "char_length(note) BETWEEN 10 AND 1000 AND note = btrim(note, E' \\t\\n\\r')");
                    table.ForeignKey(
                        name: "fk_match_human_verdict_notes_match_human_verdicts_verdict_id",
                        column: x => x.verdict_id,
                        principalTable: "match_human_verdicts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_match_human_verdict_notes_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details",
                sql: "purpose IN ('ConnectionTest','CriteriaSuggestion','MatchAssessment')");

            migrationBuilder.CreateIndex(
                name: "ix_match_assessment_evidence_cv_id",
                table: "match_assessment_evidence",
                column: "cv_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_assessment_evidence_tenant_id",
                table: "match_assessment_evidence",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_assessment_rows_assessment_id_place",
                table: "match_assessment_rows",
                columns: new[] { "assessment_id", "place" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_match_assessment_rows_criterion_id",
                table: "match_assessment_rows",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_assessment_rows_tenant_id",
                table: "match_assessment_rows",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_assessment_runs_application_id",
                table: "match_assessment_runs",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_assessments_application_id",
                table: "match_assessments",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_assessments_requested_by_user_id",
                table: "match_assessments",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_assessments_sequence",
                table: "match_assessments",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_match_assessments_tenant_id_application_id_sequence",
                table: "match_assessments",
                columns: new[] { "tenant_id", "application_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_match_human_verdict_notes_tenant_id",
                table: "match_human_verdict_notes",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_human_verdicts_actor_user_id",
                table: "match_human_verdicts",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_match_human_verdicts_assessment_id_criterion_id",
                table: "match_human_verdicts",
                columns: new[] { "assessment_id", "criterion_id" });

            migrationBuilder.CreateIndex(
                name: "ix_match_human_verdicts_sequence",
                table: "match_human_verdicts",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_match_human_verdicts_tenant_id_assessment_id_criterion_id_s",
                table: "match_human_verdicts",
                columns: new[] { "tenant_id", "assessment_id", "criterion_id", "sequence" });

            // Spec 0016 (S6, AC-9): assessments, their rows, human verdicts and their notes only grow. The trigger names follow
            // docs/conventions.md, Data rule 9, so the migration run limits the application identity to read and add (spec 0012).
            // The evidence table is ordinary on purpose: it is deleted with the CV it came from (ON DELETE CASCADE, S3), so its
            // trigger refuses only UPDATE and is not named _append_only.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_match_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END;
                $$;
                CREATE TRIGGER match_assessments_append_only BEFORE UPDATE OR DELETE ON match_assessments
                    FOR EACH ROW EXECUTE FUNCTION refuse_match_record_rewrite();
                CREATE TRIGGER match_assessments_no_truncate BEFORE TRUNCATE ON match_assessments
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_match_record_rewrite();
                CREATE TRIGGER match_assessment_rows_append_only BEFORE UPDATE OR DELETE ON match_assessment_rows
                    FOR EACH ROW EXECUTE FUNCTION refuse_match_record_rewrite();
                CREATE TRIGGER match_assessment_rows_no_truncate BEFORE TRUNCATE ON match_assessment_rows
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_match_record_rewrite();
                CREATE TRIGGER match_human_verdicts_append_only BEFORE UPDATE OR DELETE ON match_human_verdicts
                    FOR EACH ROW EXECUTE FUNCTION refuse_match_record_rewrite();
                CREATE TRIGGER match_human_verdicts_no_truncate BEFORE TRUNCATE ON match_human_verdicts
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_match_record_rewrite();
                CREATE TRIGGER match_human_verdict_notes_append_only BEFORE UPDATE OR DELETE ON match_human_verdict_notes
                    FOR EACH ROW EXECUTE FUNCTION refuse_match_record_rewrite();
                CREATE TRIGGER match_human_verdict_notes_no_truncate BEFORE TRUNCATE ON match_human_verdict_notes
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_match_record_rewrite();

                CREATE FUNCTION refuse_match_evidence_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is never updated', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END;
                $$;
                CREATE TRIGGER match_assessment_evidence_no_update BEFORE UPDATE ON match_assessment_evidence
                    FOR EACH ROW EXECUTE FUNCTION refuse_match_evidence_update();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back deletes every assessment, its evidence and every human verdict. It fails once an engine call with
            // purpose MatchAssessment is on the audit log: the restored purpose CHECK refuses that row, and the append-only
            // audit log keeps it (as spec 0014's migration).
            migrationBuilder.Sql(
                """
                DROP TRIGGER match_assessment_evidence_no_update ON match_assessment_evidence;
                DROP FUNCTION refuse_match_evidence_update();
                DROP TRIGGER match_human_verdict_notes_no_truncate ON match_human_verdict_notes;
                DROP TRIGGER match_human_verdict_notes_append_only ON match_human_verdict_notes;
                DROP TRIGGER match_human_verdicts_no_truncate ON match_human_verdicts;
                DROP TRIGGER match_human_verdicts_append_only ON match_human_verdicts;
                DROP TRIGGER match_assessment_rows_no_truncate ON match_assessment_rows;
                DROP TRIGGER match_assessment_rows_append_only ON match_assessment_rows;
                DROP TRIGGER match_assessments_no_truncate ON match_assessments;
                DROP TRIGGER match_assessments_append_only ON match_assessments;
                DROP FUNCTION refuse_match_record_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "match_assessment_evidence");

            migrationBuilder.DropTable(
                name: "match_assessment_runs");

            migrationBuilder.DropTable(
                name: "match_human_verdict_notes");

            migrationBuilder.DropTable(
                name: "match_human_verdicts");

            migrationBuilder.DropTable(
                name: "match_assessment_rows");

            migrationBuilder.DropTable(
                name: "match_assessments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details",
                sql: "purpose IN ('ConnectionTest','CriteriaSuggestion')");
        }
    }
}
