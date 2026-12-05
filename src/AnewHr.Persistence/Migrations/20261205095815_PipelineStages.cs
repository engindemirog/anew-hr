using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PipelineStages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "archive_reason",
                table: "applications",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                table: "applications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "stage_changed_at",
                table: "applications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "applications",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateTable(
                name: "audit_log_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_business_id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    to_stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    archive_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log_entries", x => x.id);
                    table.CheckConstraint("ck_audit_log_entries_action", "action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored')");
                    table.CheckConstraint("ck_audit_log_entries_archive_reason", "archive_reason IN ('DoesNotMeetCriteria','CandidateWithdrew','NoResponse','OfferDeclined','PositionClosedOrFilled','Other')");
                    table.CheckConstraint("ck_audit_log_entries_archived", "(action = 'ApplicationArchived') = (archive_reason IS NOT NULL)");
                    table.CheckConstraint("ck_audit_log_entries_candidate_business_id", "candidate_business_id ~ '^A-[0-9]{4,10}$'");
                    table.CheckConstraint("ck_audit_log_entries_from_stage", "from_stage IN ('Screening','Interview','Offer','Outcome')");
                    table.CheckConstraint("ck_audit_log_entries_to_stage", "to_stage IN ('Screening','Interview','Offer','Outcome')");
                    table.ForeignKey(
                        name: "fk_audit_log_entries_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_log_entries_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_log_entries_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "audit_rationales",
                columns: table => new
                {
                    audit_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rationale = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_rationales", x => x.audit_entry_id);
                    table.CheckConstraint("ck_audit_rationales_rationale", "char_length(btrim(rationale)) >= 10");
                    table.ForeignKey(
                        name: "fk_audit_rationales_audit_log_entries_audit_entry_id",
                        column: x => x.audit_entry_id,
                        principalTable: "audit_log_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_rationales_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_applications_archive_reason",
                table: "applications",
                sql: "archive_reason IN ('DoesNotMeetCriteria','CandidateWithdrew','NoResponse','OfferDeclined','PositionClosedOrFilled','Other')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_applications_archived",
                table: "applications",
                sql: "(archived_at IS NULL) = (archive_reason IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entries_actor_user_id",
                table: "audit_log_entries",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entries_application_id",
                table: "audit_log_entries",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entries_sequence",
                table: "audit_log_entries",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entries_tenant_id_application_id_sequence",
                table: "audit_log_entries",
                columns: new[] { "tenant_id", "application_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_rationales_tenant_id",
                table: "audit_rationales",
                column: "tenant_id");

            // S6 (spec 0011, BR-08, AC-8): the audit log and its rationales only grow, whoever writes to the tables.
            // Their own functions; the 0005-0010 functions are not touched. The table owner can still disable a
            // trigger (backlog B-35).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_audit_log_entry_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_log_entries is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER audit_log_entries_append_only
                    BEFORE UPDATE OR DELETE ON audit_log_entries
                    FOR EACH ROW EXECUTE FUNCTION refuse_audit_log_entry_rewrite();
                CREATE TRIGGER audit_log_entries_no_truncate
                    BEFORE TRUNCATE ON audit_log_entries
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_audit_log_entry_rewrite();
                CREATE FUNCTION refuse_audit_rationale_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_rationales is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER audit_rationales_append_only
                    BEFORE UPDATE OR DELETE ON audit_rationales
                    FOR EACH ROW EXECUTE FUNCTION refuse_audit_rationale_rewrite();
                CREATE TRIGGER audit_rationales_no_truncate
                    BEFORE TRUNCATE ON audit_rationales
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_audit_rationale_rewrite();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER audit_rationales_no_truncate ON audit_rationales;
                DROP TRIGGER audit_rationales_append_only ON audit_rationales;
                DROP FUNCTION refuse_audit_rationale_rewrite();
                DROP TRIGGER audit_log_entries_no_truncate ON audit_log_entries;
                DROP TRIGGER audit_log_entries_append_only ON audit_log_entries;
                DROP FUNCTION refuse_audit_log_entry_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "audit_rationales");

            migrationBuilder.DropTable(
                name: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_applications_archive_reason",
                table: "applications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_applications_archived",
                table: "applications");

            migrationBuilder.DropColumn(
                name: "archive_reason",
                table: "applications");

            migrationBuilder.DropColumn(
                name: "archived_at",
                table: "applications");

            migrationBuilder.DropColumn(
                name: "stage_changed_at",
                table: "applications");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "applications");
        }
    }
}
