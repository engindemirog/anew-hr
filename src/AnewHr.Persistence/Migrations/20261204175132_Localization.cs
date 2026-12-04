using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Localization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "preferred_language",
                table: "users",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "languages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    is_built_in = table.Column<bool>(type: "boolean", nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_languages", x => x.id);
                    table.UniqueConstraint("ak_languages_tenant_id_tag", x => new { x.tenant_id, x.tag });
                    table.ForeignKey(
                        name: "fk_languages_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "translations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_tag = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_translations", x => x.id);
                    table.ForeignKey(
                        name: "fk_translations_languages_tenant_id_language_tag",
                        columns: x => new { x.tenant_id, x.language_tag },
                        principalTable: "languages",
                        principalColumns: new[] { "tenant_id", "tag" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_languages_one_default",
                table: "languages",
                column: "tenant_id",
                unique: true,
                filter: "is_default AND removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_translations_tenant_id_language_tag_key",
                table: "translations",
                columns: new[] { "tenant_id", "language_tag", "key" },
                unique: true);

            // Spec 0006, AC-1: every organization made before this migration offers English (its default) and Turkish.
            migrationBuilder.Sql(
                """
                INSERT INTO languages (id, tenant_id, tag, name, is_built_in, is_default, created_at, updated_at)
                SELECT gen_random_uuid(), t.id, b.tag, b.name, TRUE, b.is_default, now(), now()
                FROM tenants t
                CROSS JOIN (VALUES ('en', 'English', TRUE), ('tr', 'Türkçe', FALSE)) AS b(tag, name, is_default);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "translations");

            migrationBuilder.DropTable(
                name: "languages");

            migrationBuilder.DropColumn(
                name: "preferred_language",
                table: "users");
        }
    }
}
