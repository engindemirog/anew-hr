using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "integration_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    public_id = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    secret_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    read_positions = table.Column<bool>(type: "boolean", nullable: false),
                    read_applications = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integration_keys", x => x.id);
                    table.CheckConstraint("ck_integration_keys_expiry", "expires_at > created_at");
                    table.CheckConstraint("ck_integration_keys_name", "char_length(name) BETWEEN 1 AND 100");
                    table.CheckConstraint("ck_integration_keys_permission", "read_positions OR read_applications");
                    table.CheckConstraint("ck_integration_keys_public_id", "char_length(public_id) = 12");
                    table.CheckConstraint("ck_integration_keys_revoked", "(revoked_at IS NULL) = (revoked_by_user_id IS NULL)");
                    table.CheckConstraint("ck_integration_keys_secret_hash", "octet_length(secret_hash) = 32");
                    table.ForeignKey(
                        name: "fk_integration_keys_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integration_keys_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integration_keys_users_revoked_by_user_id",
                        column: x => x.revoked_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "integration_call_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    list = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    items = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integration_call_records", x => x.id);
                    table.CheckConstraint("ck_integration_call_records_items", "items BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_integration_call_records_list", "list IN ('Positions','Applications')");
                    table.CheckConstraint("ck_integration_call_records_position", "(list = 'Applications') = (position_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_integration_call_records_integration_keys_key_id",
                        column: x => x.key_id,
                        principalTable: "integration_keys",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integration_call_records_positions_position_id",
                        column: x => x.position_id,
                        principalTable: "positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integration_call_records_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "integration_key_change_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integration_key_change_records", x => x.id);
                    table.CheckConstraint("ck_integration_key_change_records_kind", "kind IN ('Created','Revoked')");
                    table.ForeignKey(
                        name: "fk_integration_key_change_records_integration_keys_key_id",
                        column: x => x.key_id,
                        principalTable: "integration_keys",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integration_key_change_records_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integration_key_change_records_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_integration_call_records_key_id_at",
                table: "integration_call_records",
                columns: new[] { "key_id", "at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_integration_call_records_position_id",
                table: "integration_call_records",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_integration_call_records_tenant_id_at",
                table: "integration_call_records",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_integration_key_change_records_actor_user_id",
                table: "integration_key_change_records",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_integration_key_change_records_key_id",
                table: "integration_key_change_records",
                column: "key_id");

            migrationBuilder.CreateIndex(
                name: "ix_integration_key_change_records_tenant_id_at",
                table: "integration_key_change_records",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_integration_keys_created_by_user_id",
                table: "integration_keys",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_integration_keys_revoked_by_user_id",
                table: "integration_keys",
                column: "revoked_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_integration_keys_tenant_id_created_at",
                table: "integration_keys",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_integration_keys_public_id",
                table: "integration_keys",
                column: "public_id",
                unique: true);

            // Spec 0023 (S6, AC-2): the key change records and the call records only grow. The row trigger's name is the one spec
            // 0012's rights look for (<table>_append_only), so the application identity can only read and add there.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_integration_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER integration_key_change_records_append_only
                    BEFORE UPDATE OR DELETE ON integration_key_change_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_integration_record_rewrite();
                CREATE TRIGGER integration_key_change_records_no_truncate
                    BEFORE TRUNCATE ON integration_key_change_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_integration_record_rewrite();
                CREATE TRIGGER integration_call_records_append_only
                    BEFORE UPDATE OR DELETE ON integration_call_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_integration_record_rewrite();
                CREATE TRIGGER integration_call_records_no_truncate
                    BEFORE TRUNCATE ON integration_call_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_integration_record_rewrite();
                """);

            // Fix round 1 (review I-4): a revoked key stays revoked and no key row is deleted. Revoking an active key is the
            // only change the product makes; once revoked, the row is final for every identity, the owner included. The name
            // is deliberately not <table>_append_only: revoking must stay possible for the application identity (spec 0012).
            // TRUNCATE needs no trigger: both record tables reference this one, and CASCADE reaches their no-truncate triggers.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION keep_integration_key() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'integration_keys rows are never deleted' USING ERRCODE = 'insufficient_privilege';
                    END IF;
                    IF OLD.revoked_at IS NOT NULL THEN
                        RAISE EXCEPTION 'a revoked integration key stays revoked' USING ERRCODE = 'insufficient_privilege';
                    END IF;
                    RETURN NEW;
                END
                $$;
                CREATE TRIGGER integration_keys_revocation_final
                    BEFORE UPDATE OR DELETE ON integration_keys
                    FOR EACH ROW EXECUTE FUNCTION keep_integration_key();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back deletes every integration key and its records (plan 0023, A-5); nothing earlier references them.
            migrationBuilder.Sql(
                """
                DROP TRIGGER integration_keys_revocation_final ON integration_keys;
                DROP FUNCTION keep_integration_key();
                DROP TRIGGER integration_call_records_no_truncate ON integration_call_records;
                DROP TRIGGER integration_call_records_append_only ON integration_call_records;
                DROP TRIGGER integration_key_change_records_no_truncate ON integration_key_change_records;
                DROP TRIGGER integration_key_change_records_append_only ON integration_key_change_records;
                DROP FUNCTION refuse_integration_record_rewrite();
                """);

            migrationBuilder.DropTable(
                name: "integration_call_records");

            migrationBuilder.DropTable(
                name: "integration_key_change_records");

            migrationBuilder.DropTable(
                name: "integration_keys");
        }
    }
}
