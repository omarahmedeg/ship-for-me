#!/bin/bash
# Creates one database per service (each service owns its schema; nothing is shared).
set -euo pipefail

for db in identity profiles trips requests matching orders payments notifications media reviews disputes chat fraud admin; do
  psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" <<-EOSQL
    SELECT 'CREATE DATABASE shipforme_${db}'
    WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'shipforme_${db}')\gexec
EOSQL
done
