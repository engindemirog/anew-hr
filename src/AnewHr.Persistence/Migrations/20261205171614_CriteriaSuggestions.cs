using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CriteriaSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details");

            migrationBuilder.AddColumn<Guid>(
                name: "suggestion_id",
                table: "criteria",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "criteria_suggestion_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    model = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    engine_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    set_aside_count = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_criteria_suggestion_runs", x => x.id);
                    table.CheckConstraint("ck_criteria_suggestion_runs_engine_version", "engine_version ~ '^[0-9A-Za-z.+_-]{1,96}/[0-9A-Za-z.-]{1,31}$'");
                    table.CheckConstraint("ck_criteria_suggestion_runs_model", "model ~ '^[a-z0-9][a-z0-9.-]{0,63}$'");
                    table.CheckConstraint("ck_criteria_suggestion_runs_set_aside_count", "set_aside_count >= 0");
                    table.ForeignKey(
                        name: "fk_criteria_suggestion_runs_positions_position_id",
                        column: x => x.position_id,
                        principalTable: "positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criteria_suggestion_runs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criteria_suggestion_runs_users_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "criteria_suggestions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place = table.Column<short>(type: "smallint", nullable: false),
                    text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    verifiability_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    posting_passage = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_criteria_suggestions", x => x.id);
                    table.CheckConstraint("ck_criteria_suggestions_place", "place BETWEEN 1 AND 30");
                    table.CheckConstraint("ck_criteria_suggestions_type", "type IN ('Required','Preferred')");
                    table.ForeignKey(
                        name: "fk_criteria_suggestions_criteria_suggestion_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "criteria_suggestion_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criteria_suggestions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "criteria_suggestion_decisions",
                columns: table => new
                {
                    suggestion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_criteria_suggestion_decisions", x => x.suggestion_id);
                    table.CheckConstraint("ck_criteria_suggestion_decisions_criterion", "(kind = 'Dismissed') = (criterion_id IS NULL)");
                    table.CheckConstraint("ck_criteria_suggestion_decisions_kind", "kind IN ('Accepted','AcceptedWithChanges','Dismissed')");
                    table.ForeignKey(
                        name: "fk_criteria_suggestion_decisions_criteria_criterion_id",
                        column: x => x.criterion_id,
                        principalTable: "criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criteria_suggestion_decisions_criteria_suggestions_suggesti",
                        column: x => x.suggestion_id,
                        principalTable: "criteria_suggestions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criteria_suggestion_decisions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criteria_suggestion_decisions_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestion_id",
                table: "criteria",
                column: "suggestion_id",
                unique: true,
                filter: "suggestion_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details",
                sql: "purpose IN ('ConnectionTest','CriteriaSuggestion')");

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestion_decisions_actor_user_id",
                table: "criteria_suggestion_decisions",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestion_decisions_criterion_id",
                table: "criteria_suggestion_decisions",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestion_decisions_tenant_id_decided_at",
                table: "criteria_suggestion_decisions",
                columns: new[] { "tenant_id", "decided_at" });

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestion_runs_position_id",
                table: "criteria_suggestion_runs",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestion_runs_requested_by_user_id",
                table: "criteria_suggestion_runs",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestion_runs_sequence",
                table: "criteria_suggestion_runs",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestion_runs_tenant_id_position_id_sequence",
                table: "criteria_suggestion_runs",
                columns: new[] { "tenant_id", "position_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestions_run_id_place",
                table: "criteria_suggestions",
                columns: new[] { "run_id", "place" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_criteria_suggestions_tenant_id",
                table: "criteria_suggestions",
                column: "tenant_id");

            migrationBuilder.AddForeignKey(
                name: "fk_criteria_criterion_suggestions_suggestion_id",
                table: "criteria",
                column: "suggestion_id",
                principalTable: "criteria_suggestions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // S6, BR-10 (spec 0014, AC-9): an answer, its suggestions and the decisions on them only grow (spec 0011's pattern).
            // The triggers are named <table>_append_only, so spec 0012's rights run limits the application identity to read
            // and add on them. The message names the table the statement touched.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_criteria_suggestion_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER criteria_suggestion_runs_append_only
                    BEFORE UPDATE OR DELETE ON criteria_suggestion_runs
                    FOR EACH ROW EXECUTE FUNCTION refuse_criteria_suggestion_rewrite();
                CREATE TRIGGER criteria_suggestion_runs_no_truncate
                    BEFORE TRUNCATE ON criteria_suggestion_runs
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_criteria_suggestion_rewrite();
                CREATE TRIGGER criteria_suggestions_append_only
                    BEFORE UPDATE OR DELETE ON criteria_suggestions
                    FOR EACH ROW EXECUTE FUNCTION refuse_criteria_suggestion_rewrite();
                CREATE TRIGGER criteria_suggestions_no_truncate
                    BEFORE TRUNCATE ON criteria_suggestions
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_criteria_suggestion_rewrite();
                CREATE TRIGGER criteria_suggestion_decisions_append_only
                    BEFORE UPDATE OR DELETE ON criteria_suggestion_decisions
                    FOR EACH ROW EXECUTE FUNCTION refuse_criteria_suggestion_rewrite();
                CREATE TRIGGER criteria_suggestion_decisions_no_truncate
                    BEFORE TRUNCATE ON criteria_suggestion_decisions
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_criteria_suggestion_rewrite();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back drops the triggers first, then the three tables: every stored suggestion and decision is lost, and
            // criteria lose their "from a suggestion" link. It fails once an engine call with purpose CriteriaSuggestion is
            // on the audit log: the restored purpose CHECK refuses that row, and the append-only audit log keeps it
            // (review round 1, I-3).
            migrationBuilder.Sql(
                """
                DROP TRIGGER criteria_suggestion_runs_no_truncate ON criteria_suggestion_runs;
                DROP TRIGGER criteria_suggestion_runs_append_only ON criteria_suggestion_runs;
                DROP TRIGGER criteria_suggestions_no_truncate ON criteria_suggestions;
                DROP TRIGGER criteria_suggestions_append_only ON criteria_suggestions;
                DROP TRIGGER criteria_suggestion_decisions_no_truncate ON criteria_suggestion_decisions;
                DROP TRIGGER criteria_suggestion_decisions_append_only ON criteria_suggestion_decisions;
                DROP FUNCTION refuse_criteria_suggestion_rewrite();
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_criteria_criterion_suggestions_suggestion_id",
                table: "criteria");

            migrationBuilder.DropTable(
                name: "criteria_suggestion_decisions");

            migrationBuilder.DropTable(
                name: "criteria_suggestions");

            migrationBuilder.DropTable(
                name: "criteria_suggestion_runs");

            migrationBuilder.DropIndex(
                name: "ix_criteria_suggestion_id",
                table: "criteria");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details");

            migrationBuilder.DropColumn(
                name: "suggestion_id",
                table: "criteria");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_engine_details_purpose",
                table: "audit_engine_details",
                sql: "purpose IN ('ConnectionTest')");
        }
    }
}
