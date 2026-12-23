using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItAsset.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoanHandover : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "handed_over_from_id",
                table: "loan_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "handover_note",
                table: "loan_requests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "handover_offered_at",
                table: "loan_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "handover_to_id",
                table: "loan_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_loan_requests_handed_over_from_id",
                table: "loan_requests",
                column: "handed_over_from_id");

            migrationBuilder.CreateIndex(
                name: "ix_loan_requests_handover_to_id",
                table: "loan_requests",
                column: "handover_to_id");

            migrationBuilder.AddForeignKey(
                name: "fk_loan_requests_loan_requests_handed_over_from_id",
                table: "loan_requests",
                column: "handed_over_from_id",
                principalTable: "loan_requests",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_loan_requests_users_handover_to_id",
                table: "loan_requests",
                column: "handover_to_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_loan_requests_loan_requests_handed_over_from_id",
                table: "loan_requests");

            migrationBuilder.DropForeignKey(
                name: "fk_loan_requests_users_handover_to_id",
                table: "loan_requests");

            migrationBuilder.DropIndex(
                name: "ix_loan_requests_handed_over_from_id",
                table: "loan_requests");

            migrationBuilder.DropIndex(
                name: "ix_loan_requests_handover_to_id",
                table: "loan_requests");

            migrationBuilder.DropColumn(
                name: "handed_over_from_id",
                table: "loan_requests");

            migrationBuilder.DropColumn(
                name: "handover_note",
                table: "loan_requests");

            migrationBuilder.DropColumn(
                name: "handover_offered_at",
                table: "loan_requests");

            migrationBuilder.DropColumn(
                name: "handover_to_id",
                table: "loan_requests");
        }
    }
}
