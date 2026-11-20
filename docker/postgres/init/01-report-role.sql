-- Runs once, when the development database is first created.
-- The report service connects as report_ro: it can read, never write (spec sections 2 and 8).
-- Development password only; production sets its own and keeps it out of the repository.
CREATE ROLE report_ro LOGIN PASSWORD 'report_ro_dev' NOSUPERUSER NOCREATEDB NOCREATEROLE;
GRANT CONNECT ON DATABASE itasset TO report_ro;
GRANT USAGE ON SCHEMA public TO report_ro;
-- No table privileges here on purpose. The API's migrations (ReportRoleLeastPrivilege and later ones)
-- grant SELECT only on the tables and columns the reports need, so password hashes, tokens, the audit
-- log and licence keys are unreadable. A new report that needs a new table needs a migration with its GRANT.
