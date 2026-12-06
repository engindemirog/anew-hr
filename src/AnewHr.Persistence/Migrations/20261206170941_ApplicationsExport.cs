using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ApplicationsExport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries");

            migrationBuilder.CreateTable(
                name: "audit_export_details",
                columns: table => new
                {
                    audit_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rows_written = table.Column<short>(type: "smallint", nullable: false),
                    rows_left_out = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_export_details", x => x.audit_entry_id);
                    table.CheckConstraint("ck_audit_export_details_rows", "rows_written + rows_left_out <= 500");
                    table.CheckConstraint("ck_audit_export_details_rows_left_out", "rows_left_out BETWEEN 0 AND 500");
                    table.CheckConstraint("ck_audit_export_details_rows_written", "rows_written BETWEEN 0 AND 500");
                    table.ForeignKey(
                        name: "fk_audit_export_details_audit_log_entries_audit_entry_id",
                        column: x => x.audit_entry_id,
                        principalTable: "audit_log_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_export_details_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries",
                sql: "action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored','EngineCalled','EngineProviderSaved','EngineModelChanged','EngineKeyReplaced','EngineProviderRemoved','ApplicationsExported')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries",
                sql: "CASE WHEN action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored') THEN application_id IS NOT NULL AND candidate_id IS NOT NULL AND candidate_business_id IS NOT NULL AND position_id IS NOT NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL WHEN action IN ('ApplicationsExported') THEN application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NOT NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL ELSE application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL END");

            migrationBuilder.CreateIndex(
                name: "ix_audit_export_details_tenant_id",
                table: "audit_export_details",
                column: "tenant_id");

            // Spec 0021 (S6): the export details are append-only like the entry. The row trigger's name is the one spec
            // 0012's rights look for (<table>_append_only), so the application identity can only read and add here.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_audit_export_detail_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_export_details is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER audit_export_details_append_only
                    BEFORE UPDATE OR DELETE ON audit_export_details
                    FOR EACH ROW EXECUTE FUNCTION refuse_audit_export_detail_rewrite();
                CREATE TRIGGER audit_export_details_no_truncate
                    BEFORE TRUNCATE ON audit_export_details
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_audit_export_detail_rewrite();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Plan 0021, A-8: an export entry cannot be kept by the earlier action check, nor deleted (append-only), so a
            // database holding one is not taken back; say so plainly instead of failing on a check deep inside.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM audit_log_entries WHERE action = 'ApplicationsExported') THEN
                        RAISE EXCEPTION 'ApplicationsExport cannot be reverted: the audit log holds export entries, which are append-only';
                    END IF;
                END
                $$;
                DROP TRIGGER audit_export_details_no_truncate ON audit_export_details;
                DROP TRIGGER audit_export_details_append_only ON audit_export_details;
                DROP FUNCTION refuse_audit_export_detail_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "audit_export_details");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries",
                sql: "action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored','EngineCalled','EngineProviderSaved','EngineModelChanged','EngineKeyReplaced','EngineProviderRemoved')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries",
                sql: "CASE WHEN action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored') THEN application_id IS NOT NULL AND candidate_id IS NOT NULL AND candidate_business_id IS NOT NULL AND position_id IS NOT NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL ELSE application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL END");
        }
    }
}
