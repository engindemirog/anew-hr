using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Criteria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "criteria_revision",
                table: "positions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "criteria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    verifiability_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_criteria", x => x.id);
                    table.CheckConstraint("ck_criteria_type", "type IN ('Required','Preferred')");
                    table.ForeignKey(
                        name: "fk_criteria_positions_position_id",
                        column: x => x.position_id,
                        principalTable: "positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criteria_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "criterion_change_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    type_before = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    type_after = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    place_before = table.Column<int>(type: "integer", nullable: true),
                    place_after = table.Column<int>(type: "integer", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_criterion_change_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_criterion_change_records_criteria_criterion_id",
                        column: x => x.criterion_id,
                        principalTable: "criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criterion_change_records_positions_position_id",
                        column: x => x.position_id,
                        principalTable: "positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_criterion_change_records_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_criteria_position_id",
                table: "criteria",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_criteria_tenant_id_position_id_sort_order",
                table: "criteria",
                columns: new[] { "tenant_id", "position_id", "sort_order" },
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_criterion_change_records_actor_user_id",
                table: "criterion_change_records",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_criterion_change_records_criterion_id",
                table: "criterion_change_records",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "ix_criterion_change_records_position_id",
                table: "criterion_change_records",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_criterion_change_records_tenant_id_position_id_at",
                table: "criterion_change_records",
                columns: new[] { "tenant_id", "position_id", "at" });

            // S6 (spec 0009, Requirement 9): the record of criteria changes only grows, whoever writes to the table.
            // Its own function; the 0005 and 0008 functions are not touched.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_criterion_change_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'criterion_change_records is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER criterion_change_records_append_only
                    BEFORE UPDATE OR DELETE ON criterion_change_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_criterion_change_record_rewrite();
                CREATE TRIGGER criterion_change_records_no_truncate
                    BEFORE TRUNCATE ON criterion_change_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_criterion_change_record_rewrite();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER criterion_change_records_no_truncate ON criterion_change_records;
                DROP TRIGGER criterion_change_records_append_only ON criterion_change_records;
                DROP FUNCTION refuse_criterion_change_record_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "criterion_change_records");

            migrationBuilder.DropTable(
                name: "criteria");

            migrationBuilder.DropColumn(
                name: "criteria_revision",
                table: "positions");
        }
    }
}
