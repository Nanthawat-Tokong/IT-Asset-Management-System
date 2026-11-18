-- Runs once, when the development database is first created.
-- The report service connects as report_ro: it can read, never write (spec sections 2 and 8).
-- Development password only; production sets its own and keeps it out of the repository.
CREATE ROLE report_ro LOGIN PASSWORD 'report_ro_dev' NOSUPERUSER NOCREATEDB NOCREATEROLE;
GRANT CONNECT ON DATABASE itasset TO report_ro;
GRANT USAGE ON SCHEMA public TO report_ro;
-- Tables and views are created later by the API's migrations (as the itasset user): they become readable automatically.
ALTER DEFAULT PRIVILEGES FOR ROLE itasset IN SCHEMA public GRANT SELECT ON TABLES TO report_ro;
