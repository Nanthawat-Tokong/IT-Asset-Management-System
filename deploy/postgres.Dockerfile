# PostgreSQL with this system's first-start scripts baked in (they create the read-only report_ro role).
# The scripts run only when the data volume is empty, exactly as the old bind mount did.
FROM postgres:16-alpine
# Security fixes for the Alpine packages published since the base image was built.
RUN apk upgrade --no-cache
COPY deploy/postgres-init/ /docker-entrypoint-initdb.d/
