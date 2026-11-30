using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItAsset.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveLineNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_line_link_code",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ix_users_line_user_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "line_link_code",
                table: "users");

            migrationBuilder.DropColumn(
                name: "line_link_code_expires_at",
                table: "users");

            migrationBuilder.DropColumn(
                name: "line_user_id",
                table: "users");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "line_link_code",
                table: "users",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "line_link_code_expires_at",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "line_user_id",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_line_link_code",
                table: "users",
                column: "line_link_code",
                unique: true,
                filter: "line_link_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_users_line_user_id",
                table: "users",
                column: "line_user_id",
                unique: true,
                filter: "line_user_id IS NOT NULL");
        }
    }
}
