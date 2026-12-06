using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AnewHr.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MoveReasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "bulk_move_id",
                table: "audit_log_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "move_reason",
                table: "audit_log_entries",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entries_tenant_id_bulk_move_id",
                table: "audit_log_entries",
                columns: new[] { "tenant_id", "bulk_move_id" },
                filter: "bulk_move_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_bulk",
                table: "audit_log_entries",
                sql: "bulk_move_id IS NULL OR move_reason IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_move_reason",
                table: "audit_log_entries",
                sql: "move_reason IN ('MeetsMustHaves','PointsToClarify','InterviewPositive','ReferencesChecked','OfferAccepted','ProcessCompleted','Other')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_move_reason_action",
                table: "audit_log_entries",
                sql: "move_reason IS NULL OR action = 'ApplicationMoved'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_log_entries_move_reason_stage",
                table: "audit_log_entries",
                sql: "move_reason IS NULL OR ((from_stage = 'Screening' AND to_stage = 'Interview' AND move_reason IN ('MeetsMustHaves','PointsToClarify','Other')) OR (from_stage = 'Interview' AND to_stage = 'Offer' AND move_reason IN ('InterviewPositive','ReferencesChecked','Other')) OR (from_stage = 'Offer' AND to_stage = 'Outcome' AND move_reason IN ('OfferAccepted','ProcessCompleted','Other')))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_audit_log_entries_tenant_id_bulk_move_id",
                table: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_bulk",
                table: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_move_reason",
                table: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_move_reason_action",
                table: "audit_log_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_log_entries_move_reason_stage",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "bulk_move_id",
                table: "audit_log_entries");

            migrationBuilder.DropColumn(
                name: "move_reason",
                table: "audit_log_entries");
        }
    }
}
