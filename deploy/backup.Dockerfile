# The daily pg_dump job, with its script baked in so the server needs no copy of the repository for it.
FROM postgres:16-alpine
COPY deploy/backup.sh /backup.sh
ENTRYPOINT ["/bin/sh", "/backup.sh"]
