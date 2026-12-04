using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Positions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "position_number_counters",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    last_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_position_number_counters", x => new { x.tenant_id, x.year });
                    table.ForeignKey(
                        name: "fk_position_number_counters_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "positions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    unit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    hiring_manager_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    posting_text = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_positions", x => x.id);
                    table.ForeignKey(
                        name: "fk_positions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_positions_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_positions_users_hiring_manager_user_id",
                        column: x => x.hiring_manager_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "position_change_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    old_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    new_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_position_change_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_position_change_records_positions_position_id",
                        column: x => x.position_id,
                        principalTable: "positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_position_change_records_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_position_change_records_actor_user_id",
                table: "position_change_records",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_position_change_records_position_id",
                table: "position_change_records",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_position_change_records_tenant_id_at",
                table: "position_change_records",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_positions_created_by_user_id",
                table: "positions",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_positions_hiring_manager_user_id",
                table: "positions",
                column: "hiring_manager_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_positions_tenant_id_hiring_manager_user_id",
                table: "positions",
                columns: new[] { "tenant_id", "hiring_manager_user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_positions_tenant_id_year_number",
                table: "positions",
                columns: new[] { "tenant_id", "year", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_positions_tenant_id_business_id",
                table: "positions",
                columns: new[] { "tenant_id", "business_id" },
                unique: true);

            // S6: the record of position changes only grows. The database itself refuses to rewrite it, whatever
            // code or console reaches it (spec 0008, AC-9). A function of its own: spec 0005's is not touched.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_position_change_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'position_change_records is append-only' USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER position_change_records_append_only
                    BEFORE UPDATE OR DELETE ON position_change_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_position_change_record_rewrite();
                CREATE TRIGGER position_change_records_no_truncate
                    BEFORE TRUNCATE ON position_change_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_position_change_record_rewrite();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER position_change_records_no_truncate ON position_change_records;
                DROP TRIGGER position_change_records_append_only ON position_change_records;
                DROP FUNCTION refuse_position_change_record_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "position_change_records");

            migrationBuilder.DropTable(
                name: "position_number_counters");

            migrationBuilder.DropTable(
                name: "positions");
        }
    }
}
