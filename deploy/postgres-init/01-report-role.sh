#!/bin/sh
# Runs once, when the production database volume is first created.
# Creates the read-only role report-service connects as, with the password from REPORT_DB_PASSWORD.
# Which tables and columns it may read is granted by the API's migration ReportRoleLeastPrivilege
# (on its first start, because Database__MigrateOnStartup is true), never by this script.
set -e
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" -v pw="$REPORT_DB_PASSWORD" <<'EOSQL'
CREATE ROLE report_ro LOGIN PASSWORD :'pw' NOSUPERUSER NOCREATEDB NOCREATEROLE;
SELECT format('GRANT CONNECT ON DATABASE %I TO report_ro', current_database()) \gexec
GRANT USAGE ON SCHEMA public TO report_ro;
EOSQL
