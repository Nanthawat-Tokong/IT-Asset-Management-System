-- Same statements as migration ReportRoleLeastPrivilege. Run as the table owner (itasset) AFTER creating the
-- report_ro role by hand (old volume, or production), because the migration skips them while the role is missing.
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
