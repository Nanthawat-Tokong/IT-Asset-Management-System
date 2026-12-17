using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItAsset.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LifecycleDisposalsAndDepreciation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "disposals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    approval_doc_no = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    disposed_at = table.Column<DateOnly>(type: "date", nullable: false),
                    book_value_at_disposal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    proceeds = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    performed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_disposals", x => x.id);
                    table.ForeignKey(
                        name: "fk_disposals_assets_asset_id",
                        column: x => x.asset_id,
                        principalTable: "assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_disposals_users_performed_by",
                        column: x => x.performed_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_disposals_asset_id",
                table: "disposals",
                column: "asset_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_disposals_performed_by",
                table: "disposals",
                column: "performed_by");

            // One row per asset and fiscal year (1 Oct - 30 Sep, named by the Gregorian year in which it ends).
            // Daily accrual: yearly amount = (price - 1) / useful life; the first year counts days from the
            // purchase date; accrual stops on the disposal date; the book value never goes below 1 baht.
            migrationBuilder.Sql(@"
CREATE VIEW v_asset_depreciation AS
WITH base AS (
    SELECT a.id AS asset_id,
           a.purchase_date,
           a.purchase_price - 1 AS depreciable,
           c.useful_life_years AS life,
           a.purchase_price,
           d.disposed_at,
           (EXTRACT(YEAR FROM a.purchase_date)::int + CASE WHEN EXTRACT(MONTH FROM a.purchase_date) >= 10 THEN 1 ELSE 0 END) AS first_fy
    FROM assets a
    JOIN asset_categories c ON c.id = a.category_id
    LEFT JOIN disposals d ON d.asset_id = a.id
    WHERE a.purchase_date IS NOT NULL AND a.purchase_price > 1 AND c.useful_life_years > 0
),
years AS (
    SELECT b.*, fy.fy AS fiscal_year,
           make_date(fy.fy - 1, 10, 1) AS fy_start,
           make_date(fy.fy, 9, 30) AS fy_end
    FROM base b
    CROSS JOIN LATERAL generate_series(b.first_fy, b.first_fy + b.life) AS fy(fy)
),
periods AS (
    SELECT y.*,
           GREATEST(y.fy_start, y.purchase_date) AS period_start,
           LEAST(y.fy_end, COALESCE(y.disposed_at, y.fy_end)) AS period_end
    FROM years y
),
accrued AS (
    SELECT p.*,
           LEAST(p.depreciable,
                 SUM((p.depreciable / p.life) * (p.period_end - p.period_start + 1)::numeric / (p.fy_end - p.fy_start + 1))
                     OVER (PARTITION BY p.asset_id ORDER BY p.fiscal_year)) AS accumulated_raw
    FROM periods p
    WHERE p.period_end >= p.period_start
),
steps AS (
    SELECT asset_id, fiscal_year, period_start, period_end, purchase_price,
           ROUND(accumulated_raw, 2) AS accumulated_end,
           ROUND(accumulated_raw, 2) - COALESCE(LAG(ROUND(accumulated_raw, 2)) OVER (PARTITION BY asset_id ORDER BY fiscal_year), 0) AS amount
    FROM accrued
)
SELECT asset_id,
       fiscal_year,
       period_start,
       period_end,
       amount,
       accumulated_end,
       purchase_price - accumulated_end AS book_value_end
FROM steps
WHERE amount > 0;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_asset_depreciation;");

            migrationBuilder.DropTable(
                name: "disposals");
        }
    }
}
