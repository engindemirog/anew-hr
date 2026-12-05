using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EngineProvider : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries");

            migrationBuilder.AlterColumn<string>(
                name: "to_stage",
                table: "audit_log_entries",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.AlterColumn<Guid>(
                name: "position_id",
                table: "audit_log_entries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<string>(
                name: "from_stage",
                table: "audit_log_entries",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.AlterColumn<Guid>(
                name: "candidate_id",
                table: "audit_log_entries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<string>(
                name: "candidate_business_id",
                table: "audit_log_entries",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.AlterColumn<Guid>(
                name: "application_id",
                table: "audit_log_entries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateTable(
                name: "audit_engine_details",
                columns: table => new
                {
                    audit_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    model = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    purpose = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    engine_version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    attempts = table.Column<short>(type: "smallint", nullable: true),
                    duration_ms = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_engine_details", x => x.audit_entry_id);
                    table.CheckConstraint("ck_audit_engine_details_attempts", "attempts BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_audit_engine_details_call", "(purpose IS NULL AND engine_version IS NULL AND outcome IS NULL AND attempts IS NULL AND duration_ms IS NULL AND provider IS NOT NULL) OR (purpose IS NOT NULL AND engine_version IS NOT NULL AND outcome IS NOT NULL AND attempts IS NOT NULL AND duration_ms IS NOT NULL AND (provider IS NULL) = (outcome = 'NotConfigured'))");
                    table.CheckConstraint("ck_audit_engine_details_duration_ms", "duration_ms >= 0");
                    table.CheckConstraint("ck_audit_engine_details_engine_version", "engine_version ~ '^[0-9A-Za-z.+_-]{1,96}/[0-9A-Za-z.-]{1,31}$'");
                    table.CheckConstraint("ck_audit_engine_details_model", "model ~ '^[a-z0-9][a-z0-9.-]{0,63}$'");
                    table.CheckConstraint("ck_audit_engine_details_outcome", "outcome IN ('Succeeded','NotConfigured','KeyRejected','ModelNotAvailable','Unreachable','RateLimited','TimeLimit','InvalidAnswer','Cancelled')");
                    table.CheckConstraint("ck_audit_engine_details_provider", "provider IN ('Anthropic')");
                    table.CheckConstraint("ck_audit_engine_details_provider_model", "(provider IS NULL) = (model IS NULL)");
                    table.CheckConstraint("ck_audit_engine_details_purpose", "purpose IN ('ConnectionTest')");
                    table.ForeignKey(
                        name: "fk_audit_engine_details_audit_log_entries_audit_entry_id",
                        column: x => x.audit_entry_id,
                        principalTable: "audit_log_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_engine_details_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "engine_provider_setups",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    model = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    protected_key = table.Column<string>(type: "text", nullable: false),
                    key_last_four = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    last_test_outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    last_tested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_engine_provider_setups", x => x.tenant_id);
                    table.CheckConstraint("ck_engine_provider_setups_key_last_four", "char_length(key_last_four) BETWEEN 1 AND 4");
                    table.CheckConstraint("ck_engine_provider_setups_last_test", "(last_test_outcome IS NULL) = (last_tested_at IS NULL)");
                    table.CheckConstraint("ck_engine_provider_setups_last_test_outcome", "last_test_outcome IN ('Connected','KeyRejected','ModelNotAvailable','Unreachable','RateLimited')");
                    table.CheckConstraint("ck_engine_provider_setups_model", "model ~ '^[a-z0-9][a-z0-9.-]{0,63}$'");
                    table.CheckConstraint("ck_engine_provider_setups_protected_key", "protected_key ~ '^k1\\.[A-Za-z0-9+/]+=*$'");
                    table.CheckConstraint("ck_engine_provider_setups_provider", "provider IN ('Anthropic')");
                    table.ForeignKey(
                        name: "fk_engine_provider_setups_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_engine_provider_setups_users_updated_by_user_id",
                        column: x => x.updated_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries",
                sql: "action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored','EngineCalled','EngineProviderSaved','EngineModelChanged','EngineKeyReplaced','EngineProviderRemoved')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries",
                sql: "CASE WHEN action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored') THEN application_id IS NOT NULL AND candidate_id IS NOT NULL AND candidate_business_id IS NOT NULL AND position_id IS NOT NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL ELSE application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL END");

            migrationBuilder.CreateIndex(
                name: "ix_audit_engine_details_tenant_id",
                table: "audit_engine_details",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_engine_provider_setups_updated_by_user_id",
                table: "engine_provider_setups",
                column: "updated_by_user_id");

            // S6 (spec 0013, AC-8): an engine entry's details only grow, like the entry (spec 0011's pattern). The trigger
            // is named <table>_append_only, so spec 0012's least-privilege role also takes UPDATE and DELETE away from it.
            // The table owner can still disable a trigger (backlog B-35).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_audit_engine_detail_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_engine_details is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER audit_engine_details_append_only
                    BEFORE UPDATE OR DELETE ON audit_engine_details
                    FOR EACH ROW EXECUTE FUNCTION refuse_audit_engine_detail_rewrite();
                CREATE TRIGGER audit_engine_details_no_truncate
                    BEFORE TRUNCATE ON audit_engine_details
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_audit_engine_detail_rewrite();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back works only while the log holds no engine entry: the append-only triggers refuse removing one.
            migrationBuilder.Sql(
                """
                DROP TRIGGER audit_engine_details_no_truncate ON audit_engine_details;
                DROP TRIGGER audit_engine_details_append_only ON audit_engine_details;
                DROP FUNCTION refuse_audit_engine_detail_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "audit_engine_details");

            migrationBuilder.DropTable(
                name: "engine_provider_setups");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries");

            migrationBuilder.AlterColumn<string>(
                name: "to_stage",
                table: "audit_log_entries",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "position_id",
                table: "audit_log_entries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "from_stage",
                table: "audit_log_entries",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "candidate_id",
                table: "audit_log_entries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "candidate_business_id",
                table: "audit_log_entries",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "application_id",
                table: "audit_log_entries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries",
                sql: "action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored')");
        }
    }
}
