using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItAsset.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LicenseKeyEncryption : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "license_key_encrypted",
                table: "assets",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "license_key_encrypted",
                table: "assets");
        }
    }
}
