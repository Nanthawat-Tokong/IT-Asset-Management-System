using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItAsset.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportRoleLeastPrivilege : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Least privilege for the report-service database role (spec: read-only, and no secrets).
            // The role is created by docker/postgres/init (and by the operator in production), so every
            // statement is skipped when it does not exist. It runs as the migrating user, who owns the tables.
            // The report-service JUnit tests extract the section between the two markers and run it as-is.
            migrationBuilder.Sql(@"
-- BEGIN report_ro grants
DO $report_ro$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'report_ro') THEN
        -- Tables created from now on are NOT readable until a migration grants them explicitly.
        ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE SELECT ON TABLES FROM report_ro;
        REVOKE ALL ON ALL TABLES IN SCHEMA public FROM report_ro;
        REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM report_ro;

        GRANT SELECT ON asset_categories, departments, locations, maintenance_records, disposals,
            stock_counts, stock_count_items, v_asset_depreciation TO report_ro;
        -- Everything the reports use, but never license_key (encrypted licence keys stay out of reports).
        GRANT SELECT (id, asset_code, gov_asset_no, category_id, brand, model, spec, serial_number,
            purchase_date, purchase_price, vendor_id, contract_id, warranty_start, warranty_end,
            license_expiry, location_id, department_id, holder_user_id, status, status_before_repair,
            next_maintenance_date, qr_raw, notes, created_at, updated_at) ON assets TO report_ro;
        -- Holder names only: no password hash, e-mail or login state.
        GRANT SELECT (id, full_name) ON users TO report_ro;
    END IF;
END
$report_ro$;
-- END report_ro grants
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty: rolling back must never widen what the report role can read.
        }
    }
}
