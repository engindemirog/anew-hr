using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CandidateCvs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "candidate_cv_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cv_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    arrival = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    format = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    text_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_candidate_cv_records", x => x.id);
                    table.CheckConstraint("ck_candidate_cv_records_arrival", "arrival IN ('Upload','Import')");
                    table.CheckConstraint("ck_candidate_cv_records_format", "format IN ('Pdf','Docx')");
                    table.CheckConstraint("ck_candidate_cv_records_kind", "kind IN ('Uploaded','Replaced','Removed')");
                    table.CheckConstraint("ck_candidate_cv_records_text_state", "text_state IN ('TextRead','NoTextFound')");
                    table.ForeignKey(
                        name: "fk_candidate_cv_records_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_candidate_cv_records_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_candidate_cv_records_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "candidate_cvs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    format = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    page_count = table.Column<int>(type: "integer", nullable: true),
                    text_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    arrival = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    uploaded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    redaction_version = table.Column<int>(type: "integer", nullable: false),
                    original_sealed = table.Column<byte[]>(type: "bytea", nullable: false),
                    evidence_sealed = table.Column<byte[]>(type: "bytea", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_candidate_cvs", x => x.id);
                    table.CheckConstraint("ck_candidate_cvs_arrival", "arrival IN ('Upload','Import')");
                    table.CheckConstraint("ck_candidate_cvs_evidence", "(text_state = 'TextRead') = (evidence_sealed IS NOT NULL)");
                    table.CheckConstraint("ck_candidate_cvs_format", "format IN ('Pdf','Docx')");
                    table.CheckConstraint("ck_candidate_cvs_pages", "(format = 'Pdf') = (page_count IS NOT NULL) AND (page_count IS NULL OR page_count BETWEEN 1 AND 20)");
                    table.CheckConstraint("ck_candidate_cvs_size", "size_bytes BETWEEN 1 AND 5242880");
                    table.CheckConstraint("ck_candidate_cvs_text_state", "text_state IN ('TextRead','NoTextFound')");
                    table.ForeignKey(
                        name: "fk_candidate_cvs_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_candidate_cvs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_candidate_cvs_users_uploaded_by_user_id",
                        column: x => x.uploaded_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_candidate_cv_records_actor_user_id",
                table: "candidate_cv_records",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_candidate_cv_records_candidate_id",
                table: "candidate_cv_records",
                column: "candidate_id");

            migrationBuilder.CreateIndex(
                name: "ix_candidate_cv_records_sequence",
                table: "candidate_cv_records",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_candidate_cv_records_tenant_id_candidate_id_sequence",
                table: "candidate_cv_records",
                columns: new[] { "tenant_id", "candidate_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_candidate_cvs_candidate_id",
                table: "candidate_cvs",
                column: "candidate_id");

            migrationBuilder.CreateIndex(
                name: "ix_candidate_cvs_uploaded_by_user_id",
                table: "candidate_cvs",
                column: "uploaded_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_candidate_cvs_tenant_id_candidate_id",
                table: "candidate_cvs",
                columns: new[] { "tenant_id", "candidate_id" },
                unique: true);

            // Spec 0015, Requirement 9 (S6): the CV record only grows. The trigger names follow docs/conventions.md, Data rule 9, so
            // the migration run limits the application identity to read and add on the table (spec 0012).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_candidate_cv_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END;
                $$;
                CREATE TRIGGER candidate_cv_records_append_only
                    BEFORE UPDATE OR DELETE ON candidate_cv_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_candidate_cv_record_rewrite();
                CREATE TRIGGER candidate_cv_records_no_truncate
                    BEFORE TRUNCATE ON candidate_cv_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_candidate_cv_record_rewrite();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back deletes every stored CV and its record.
            migrationBuilder.Sql(
                """
                DROP TRIGGER candidate_cv_records_no_truncate ON candidate_cv_records;
                DROP TRIGGER candidate_cv_records_append_only ON candidate_cv_records;
                DROP FUNCTION refuse_candidate_cv_record_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "candidate_cv_records");

            migrationBuilder.DropTable(
                name: "candidate_cvs");
        }
    }
}
