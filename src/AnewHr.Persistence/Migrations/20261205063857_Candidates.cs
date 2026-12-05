using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Candidates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "candidate_number_counters",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_candidate_number_counters", x => x.tenant_id);
                    table.ForeignKey(
                        name: "fk_candidate_number_counters_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "candidates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    business_number = table.Column<int>(type: "integer", nullable: false),
                    full_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    consent_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    consent_date = table.Column<DateOnly>(type: "date", nullable: true),
                    retention_ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_candidates", x => x.id);
                    table.CheckConstraint("ck_candidates_consent_date", "(consent_status = 'NotGiven') = (consent_date IS NULL)");
                    table.CheckConstraint("ck_candidates_consent_status", "consent_status IN ('NotGiven','Given','Withdrawn')");
                    table.CheckConstraint("ck_candidates_contact", "email IS NOT NULL OR phone IS NOT NULL");
                    table.CheckConstraint("ck_candidates_source", "source IN ('Email','Referral','JobBoard','Other')");
                    table.ForeignKey(
                        name: "fk_candidates_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_candidates_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "applications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    masked = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_applications", x => x.id);
                    table.CheckConstraint("ck_applications_stage", "stage IN ('Screening','Interview','Offer','Outcome')");
                    table.ForeignKey(
                        name: "fk_applications_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_applications_positions_position_id",
                        column: x => x.position_id,
                        principalTable: "positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_applications_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_applications_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "candidate_change_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    old_consent_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    new_consent_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_candidate_change_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_candidate_change_records_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_candidate_change_records_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "application_change_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    new_stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_application_change_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_application_change_records_applications_application_id",
                        column: x => x.application_id,
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_application_change_records_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalTable: "candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_application_change_records_positions_position_id",
                        column: x => x.position_id,
                        principalTable: "positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_application_change_records_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_application_change_records_actor_user_id",
                table: "application_change_records",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_application_change_records_application_id",
                table: "application_change_records",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_application_change_records_candidate_id",
                table: "application_change_records",
                column: "candidate_id");

            migrationBuilder.CreateIndex(
                name: "ix_application_change_records_position_id",
                table: "application_change_records",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_application_change_records_tenant_id_at",
                table: "application_change_records",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_applications_candidate_id",
                table: "applications",
                column: "candidate_id");

            migrationBuilder.CreateIndex(
                name: "ix_applications_created_by_user_id",
                table: "applications",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_applications_position_id",
                table: "applications",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_applications_tenant_id_position_id_applied_at",
                table: "applications",
                columns: new[] { "tenant_id", "position_id", "applied_at" });

            migrationBuilder.CreateIndex(
                name: "ux_applications_tenant_id_candidate_id_position_id",
                table: "applications",
                columns: new[] { "tenant_id", "candidate_id", "position_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_candidate_change_records_actor_user_id",
                table: "candidate_change_records",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_candidate_change_records_candidate_id",
                table: "candidate_change_records",
                column: "candidate_id");

            migrationBuilder.CreateIndex(
                name: "ix_candidate_change_records_tenant_id_at",
                table: "candidate_change_records",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_candidates_created_by_user_id",
                table: "candidates",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_candidates_tenant_id_business_number",
                table: "candidates",
                columns: new[] { "tenant_id", "business_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_candidates_tenant_id_business_id",
                table: "candidates",
                columns: new[] { "tenant_id", "business_id" },
                unique: true);

            // S6 (spec 0010, Requirement 9): the records of candidate and application changes only grow, whoever
            // writes to the tables. Their own functions; the 0005, 0008 and 0009 functions are not touched.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_candidate_change_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'candidate_change_records is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER candidate_change_records_append_only
                    BEFORE UPDATE OR DELETE ON candidate_change_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_candidate_change_record_rewrite();
                CREATE TRIGGER candidate_change_records_no_truncate
                    BEFORE TRUNCATE ON candidate_change_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_candidate_change_record_rewrite();
                CREATE FUNCTION refuse_application_change_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'application_change_records is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER application_change_records_append_only
                    BEFORE UPDATE OR DELETE ON application_change_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_application_change_record_rewrite();
                CREATE TRIGGER application_change_records_no_truncate
                    BEFORE TRUNCATE ON application_change_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_application_change_record_rewrite();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER application_change_records_no_truncate ON application_change_records;
                DROP TRIGGER application_change_records_append_only ON application_change_records;
                DROP FUNCTION refuse_application_change_record_rewrite();
                DROP TRIGGER candidate_change_records_no_truncate ON candidate_change_records;
                DROP TRIGGER candidate_change_records_append_only ON candidate_change_records;
                DROP FUNCTION refuse_candidate_change_record_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "application_change_records");

            migrationBuilder.DropTable(
                name: "candidate_change_records");

            migrationBuilder.DropTable(
                name: "candidate_number_counters");

            migrationBuilder.DropTable(
                name: "applications");

            migrationBuilder.DropTable(
                name: "candidates");
        }
    }
}
