using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Webhooks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "webhook_endpoints",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    sends_application_created = table.Column<bool>(type: "boolean", nullable: false),
                    sends_stage_changed = table.Column<bool>(type: "boolean", nullable: false),
                    sealed_secret = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status_changed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhook_endpoints", x => x.id);
                    table.CheckConstraint("ck_webhook_endpoints_events", "sends_application_created OR sends_stage_changed");
                    table.CheckConstraint("ck_webhook_endpoints_name", "char_length(name) BETWEEN 1 AND 100");
                    table.CheckConstraint("ck_webhook_endpoints_secret", "(sealed_secret IS NULL) = (status = 'Deleted')");
                    table.CheckConstraint("ck_webhook_endpoints_status", "status IN ('Active','Disabled','Deleted')");
                    table.CheckConstraint("ck_webhook_endpoints_status_changed", "(status_changed_at IS NULL) = (status_changed_by_user_id IS NULL)");
                    table.CheckConstraint("ck_webhook_endpoints_url", "char_length(url) BETWEEN 1 AND 2048");
                    table.ForeignKey(
                        name: "fk_webhook_endpoints_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_webhook_endpoints_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_webhook_endpoints_users_status_changed_by_user_id",
                        column: x => x.status_changed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "webhook_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    position_business_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    candidate_business_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    from_stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    to_stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhook_events", x => x.id);
                    table.CheckConstraint("ck_webhook_events_business_ids", "char_length(position_business_id) BETWEEN 1 AND 32 AND char_length(candidate_business_id) BETWEEN 1 AND 32");
                    table.CheckConstraint("ck_webhook_events_stage_codes", "(stage IS NULL OR stage IN ('Screening','Interview','Offer','Outcome')) AND (from_stage IS NULL OR from_stage IN ('Screening','Interview','Offer','Outcome')) AND (to_stage IS NULL OR to_stage IN ('Screening','Interview','Offer','Outcome'))");
                    table.CheckConstraint("ck_webhook_events_stages", "(type = 'ApplicationCreated' AND stage IS NOT NULL AND from_stage IS NULL AND to_stage IS NULL) OR (type = 'ApplicationStageChanged' AND stage IS NULL AND from_stage IS NOT NULL AND to_stage IS NOT NULL AND from_stage <> to_stage)");
                    table.CheckConstraint("ck_webhook_events_type", "type IN ('ApplicationCreated','ApplicationStageChanged')");
                    table.ForeignKey(
                        name: "fk_webhook_events_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "webhook_endpoint_change_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endpoint_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhook_endpoint_change_records", x => x.id);
                    table.CheckConstraint("ck_webhook_endpoint_change_records_kind", "kind IN ('Registered','Disabled','Enabled','Deleted')");
                    table.ForeignKey(
                        name: "fk_webhook_endpoint_change_records_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_webhook_endpoint_change_records_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_webhook_endpoint_change_records_webhook_endpoints_endpoint_",
                        column: x => x.endpoint_id,
                        principalTable: "webhook_endpoints",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "webhook_deliveries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endpoint_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lease_token = table.Column<Guid>(type: "uuid", nullable: true),
                    last_outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    last_status_code = table.Column<int>(type: "integer", nullable: true),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhook_deliveries", x => x.id);
                    table.CheckConstraint("ck_webhook_deliveries_attempts", "attempts BETWEEN 0 AND 6");
                    table.CheckConstraint("ck_webhook_deliveries_last_attempt", "(last_outcome IS NULL) = (last_attempt_at IS NULL)");
                    table.CheckConstraint("ck_webhook_deliveries_lease", "(lease_until IS NULL) = (lease_token IS NULL)");
                    table.CheckConstraint("ck_webhook_deliveries_outcome", "last_outcome IS NULL OR last_outcome IN ('Delivered','HttpStatus','TimedOut','ConnectionFailed','TlsFailed','AddressNotAllowed','RedirectNotFollowed','BodyTooLarge','SecretUnreadable')");
                    table.CheckConstraint("ck_webhook_deliveries_status", "status IN ('Pending','Delivered','Failed','Cancelled')");
                    table.ForeignKey(
                        name: "fk_webhook_deliveries_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_webhook_deliveries_webhook_endpoints_endpoint_id",
                        column: x => x.endpoint_id,
                        principalTable: "webhook_endpoints",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_webhook_deliveries_webhook_events_event_id",
                        column: x => x.event_id,
                        principalTable: "webhook_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "webhook_attempt_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endpoint_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status_code = table.Column<int>(type: "integer", nullable: true),
                    duration_ms = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhook_attempt_records", x => x.id);
                    table.CheckConstraint("ck_webhook_attempt_records_duration", "duration_ms >= 0");
                    table.CheckConstraint("ck_webhook_attempt_records_outcome", "outcome IN ('Delivered','HttpStatus','TimedOut','ConnectionFailed','TlsFailed','AddressNotAllowed','RedirectNotFollowed','BodyTooLarge','SecretUnreadable')");
                    table.CheckConstraint("ck_webhook_attempt_records_status_code", "status_code IS NULL OR status_code BETWEEN 100 AND 999");
                    table.ForeignKey(
                        name: "fk_webhook_attempt_records_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_webhook_attempt_records_webhook_deliveries_delivery_id",
                        column: x => x.delivery_id,
                        principalTable: "webhook_deliveries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_webhook_attempt_records_webhook_endpoints_endpoint_id",
                        column: x => x.endpoint_id,
                        principalTable: "webhook_endpoints",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_webhook_attempt_records_delivery_id",
                table: "webhook_attempt_records",
                column: "delivery_id");

            migrationBuilder.CreateIndex(
                name: "ix_webhook_attempt_records_endpoint_id_at",
                table: "webhook_attempt_records",
                columns: new[] { "endpoint_id", "at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_webhook_attempt_records_tenant_id",
                table: "webhook_attempt_records",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_webhook_deliveries_due",
                table: "webhook_deliveries",
                column: "next_attempt_at",
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_webhook_deliveries_endpoint_id_created_at",
                table: "webhook_deliveries",
                columns: new[] { "endpoint_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_webhook_deliveries_event_id_endpoint_id",
                table: "webhook_deliveries",
                columns: new[] { "event_id", "endpoint_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_webhook_deliveries_tenant_id",
                table: "webhook_deliveries",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_webhook_endpoint_change_records_actor_user_id",
                table: "webhook_endpoint_change_records",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_webhook_endpoint_change_records_endpoint_id",
                table: "webhook_endpoint_change_records",
                column: "endpoint_id");

            migrationBuilder.CreateIndex(
                name: "ix_webhook_endpoint_change_records_tenant_id_at",
                table: "webhook_endpoint_change_records",
                columns: new[] { "tenant_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_webhook_endpoints_created_by_user_id",
                table: "webhook_endpoints",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_webhook_endpoints_status_changed_by_user_id",
                table: "webhook_endpoints",
                column: "status_changed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_webhook_endpoints_tenant_id_created_at",
                table: "webhook_endpoints",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_webhook_events_tenant_id_occurred_at",
                table: "webhook_events",
                columns: new[] { "tenant_id", "occurred_at" });

            // Spec 0024 (AC-1): a name is unique among the organization's endpoints that are not deleted, case ignored —
            // the same lower() the repository compares with. A deleted endpoint frees its name.
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX ux_webhook_endpoints_active_name ON webhook_endpoints (tenant_id, lower(name)) WHERE status <> 'Deleted';
                """);

            // Spec 0024 (S6, AC-7): the endpoint change records, the events and the attempt records only grow. The row
            // trigger's name is the one spec 0012's rights look for (<table>_append_only), so the application identity can
            // only read and add there. The endpoints and the delivery queue stay ordinary tables (plan A-5).
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_webhook_record_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER webhook_endpoint_change_records_append_only
                    BEFORE UPDATE OR DELETE ON webhook_endpoint_change_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_webhook_record_rewrite();
                CREATE TRIGGER webhook_endpoint_change_records_no_truncate
                    BEFORE TRUNCATE ON webhook_endpoint_change_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_webhook_record_rewrite();
                CREATE TRIGGER webhook_events_append_only
                    BEFORE UPDATE OR DELETE ON webhook_events
                    FOR EACH ROW EXECUTE FUNCTION refuse_webhook_record_rewrite();
                CREATE TRIGGER webhook_events_no_truncate
                    BEFORE TRUNCATE ON webhook_events
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_webhook_record_rewrite();
                CREATE TRIGGER webhook_attempt_records_append_only
                    BEFORE UPDATE OR DELETE ON webhook_attempt_records
                    FOR EACH ROW EXECUTE FUNCTION refuse_webhook_record_rewrite();
                CREATE TRIGGER webhook_attempt_records_no_truncate
                    BEFORE TRUNCATE ON webhook_attempt_records
                    FOR EACH STATEMENT EXECUTE FUNCTION refuse_webhook_record_rewrite();
                """);

            // Plan 0024, fix round 1 (VERIFY round 1, Info-5): the product never deletes an endpoint (it marks it
            // Deleted) or a delivery (it cancels it), so the database refuses a delete for every identity. A REVOKE would
            // not last: spec 0012's rights grant the ordinary tables' rights again after every migration run. The names
            // are not <table>_append_only: both tables are still updated as they are worked.
            migrationBuilder.Sql(
                """
                CREATE FUNCTION refuse_webhook_row_delete() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% rows are never deleted', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                CREATE TRIGGER webhook_endpoints_no_delete
                    BEFORE DELETE ON webhook_endpoints
                    FOR EACH ROW EXECUTE FUNCTION refuse_webhook_row_delete();
                CREATE TRIGGER webhook_deliveries_no_delete
                    BEFORE DELETE ON webhook_deliveries
                    FOR EACH ROW EXECUTE FUNCTION refuse_webhook_row_delete();
                """);

            // Plan 0024, fix round 1 (review round 1, L-2): the claim counts each endpoint's held deliveries; only the
            // few held rows are indexed, however long the queue grows.
            migrationBuilder.Sql(
                """
                CREATE INDEX ix_webhook_deliveries_held ON webhook_deliveries (endpoint_id) WHERE status = 'Pending' AND lease_until IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back deletes every endpoint, event, delivery and record of this spec; nothing earlier references them.
            migrationBuilder.Sql(
                """
                DROP INDEX ix_webhook_deliveries_held;
                DROP TRIGGER webhook_deliveries_no_delete ON webhook_deliveries;
                DROP TRIGGER webhook_endpoints_no_delete ON webhook_endpoints;
                DROP FUNCTION refuse_webhook_row_delete();
                DROP TRIGGER webhook_attempt_records_no_truncate ON webhook_attempt_records;
                DROP TRIGGER webhook_attempt_records_append_only ON webhook_attempt_records;
                DROP TRIGGER webhook_events_no_truncate ON webhook_events;
                DROP TRIGGER webhook_events_append_only ON webhook_events;
                DROP TRIGGER webhook_endpoint_change_records_no_truncate ON webhook_endpoint_change_records;
                DROP TRIGGER webhook_endpoint_change_records_append_only ON webhook_endpoint_change_records;
                DROP FUNCTION refuse_webhook_record_rewrite();
                DROP INDEX ux_webhook_endpoints_active_name;
                """);

            migrationBuilder.DropTable(
                name: "webhook_attempt_records");

            migrationBuilder.DropTable(
                name: "webhook_endpoint_change_records");

            migrationBuilder.DropTable(
                name: "webhook_deliveries");

            migrationBuilder.DropTable(
                name: "webhook_endpoints");

            migrationBuilder.DropTable(
                name: "webhook_events");
        }
    }
}
