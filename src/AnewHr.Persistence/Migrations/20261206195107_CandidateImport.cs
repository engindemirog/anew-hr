using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CandidateImport : Migration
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

            migrationBuilder.AddColumn<Guid>(
                name: "import_entry_id",
                table: "candidate_change_records",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "import_entry_id",
                table: "application_change_records",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "audit_import_details",
                columns: table => new
                {
                    audit_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidates_created = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_import_details", x => x.audit_entry_id);
                    table.CheckConstraint("ck_audit_import_details_candidates_created", "candidates_created BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "fk_audit_import_details_audit_log_entries_audit_entry_id",
                        column: x => x.audit_entry_id,
                        principalTable: "audit_log_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_import_details_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_candidate_change_records_import_entry_id",
                table: "candidate_change_records",
                column: "import_entry_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_candidate_change_records_import_entry",
                table: "candidate_change_records",
                sql: "import_entry_id IS NULL OR kind = 'Created'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries",
                sql: "action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored','EngineCalled','EngineProviderSaved','EngineModelChanged','EngineKeyReplaced','EngineProviderRemoved','ApplicationsExported','CandidatesImported')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries",
                sql: "CASE WHEN action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored') THEN application_id IS NOT NULL AND candidate_id IS NOT NULL AND candidate_business_id IS NOT NULL AND position_id IS NOT NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL WHEN action IN ('ApplicationsExported','CandidatesImported') THEN application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NOT NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL ELSE application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL END");

            migrationBuilder.CreateIndex(
                name: "ix_application_change_records_import_entry_id",
                table: "application_change_records",
                column: "import_entry_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_application_change_records_import_entry",
                table: "application_change_records",
                sql: "import_entry_id IS NULL OR kind = 'Created'");

            migrationBuilder.CreateIndex(
                name: "ix_audit_import_details_tenant_id",
                table: "audit_import_details",
                column: "tenant_id");

            migrationBuilder.AddForeignKey(
                name: "fk_application_change_records_audit_log_entries_import_entry_id",
                table: "application_change_records",
                column: "import_entry_id",
                principalTable: "audit_log_entries",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_candidate_change_records_audit_log_entries_import_entry_id",
                table: "candidate_change_records",
                column: "import_entry_id",
                principalTable: "audit_log_entries",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Spec 0022 (S6): the import details are append-only like the entry. The row trigger's name is the one spec
            // 0012's rights look for (<table>_append_only), so the application identity can only read and add here.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_audit_import_detail_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_import_details is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER audit_import_details_append_only
                    BEFORE UPDATE OR DELETE ON audit_import_details
                    FOR EACH ROW EXECUTE FUNCTION refuse_audit_import_detail_rewrite();
                CREATE TRIGGER audit_import_details_no_truncate
                    BEFORE TRUNCATE ON audit_import_details
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_audit_import_detail_rewrite();
                """);

            // Spec 0022 (Clarify, Duplicates): an import matches the organization's candidates by e-mail with the ASCII letters
            // folded (COLLATE "C": A-Z only, whatever the locale, as EmailKey.Of) and by the phone's digits. The repository's
            // query uses exactly these expressions (plan Risks; fix round 1, A-12).
            migrationBuilder.Sql(
                """
                CREATE INDEX ix_candidates_tenant_lower_email ON candidates (tenant_id, lower(email COLLATE "C")) WHERE email IS NOT NULL;
                CREATE INDEX ix_candidates_tenant_phone_digits ON candidates (tenant_id, regexp_replace(phone, '[^0-9]', '', 'g')) WHERE phone IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // As plan 0021, A-8: an import entry cannot be kept by the earlier action check, nor deleted (append-only), and the
            // records of change name it; a database holding one is not taken back — say so plainly.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM audit_log_entries WHERE action = 'CandidatesImported') THEN
                        RAISE EXCEPTION 'CandidateImport cannot be reverted: the audit log holds import entries, which are append-only';
                    END IF;
                END
                $$;
                DROP INDEX ix_candidates_tenant_phone_digits;
                DROP INDEX ix_candidates_tenant_lower_email;
                DROP TRIGGER audit_import_details_no_truncate ON audit_import_details;
                DROP TRIGGER audit_import_details_append_only ON audit_import_details;
                DROP FUNCTION refuse_audit_import_detail_rewrite();
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_application_change_records_audit_log_entries_import_entry_id",
                table: "application_change_records");

            migrationBuilder.DropForeignKey(
                name: "fk_candidate_change_records_audit_log_entries_import_entry_id",
                table: "candidate_change_records");

            migrationBuilder.DropTable(
                name: "audit_import_details");

            migrationBuilder.DropIndex(
                name: "ix_candidate_change_records_import_entry_id",
                table: "candidate_change_records");

            migrationBuilder.DropCheckConstraint(
                name: "ck_candidate_change_records_import_entry",
                table: "candidate_change_records");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries");

            migrationBuilder.DropIndex(
                name: "ix_application_change_records_import_entry_id",
                table: "application_change_records");

            migrationBuilder.DropCheckConstraint(
                name: "ck_application_change_records_import_entry",
                table: "application_change_records");

            migrationBuilder.DropColumn(
                name: "import_entry_id",
                table: "candidate_change_records");

            migrationBuilder.DropColumn(
                name: "import_entry_id",
                table: "application_change_records");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_action",
                table: "audit_log_entries",
                sql: "action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored','EngineCalled','EngineProviderSaved','EngineModelChanged','EngineKeyReplaced','EngineProviderRemoved','ApplicationsExported')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_subject",
                table: "audit_log_entries",
                sql: "CASE WHEN action IN ('ApplicationMoved','ApplicationArchived','ApplicationRestored') THEN application_id IS NOT NULL AND candidate_id IS NOT NULL AND candidate_business_id IS NOT NULL AND position_id IS NOT NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL WHEN action IN ('ApplicationsExported') THEN application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NOT NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL ELSE application_id IS NULL AND candidate_id IS NULL AND candidate_business_id IS NULL AND position_id IS NULL AND from_stage IS NULL AND to_stage IS NULL AND archive_reason IS NULL END");
        }
    }
}
