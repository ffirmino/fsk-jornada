#!/bin/sh
# Executado só na primeira subida do volume do banco.
# fsk_owner (POSTGRES_USER) é o dono: roda as migrations e instala o schema do Hangfire.
# fsk_app é o usuário da API: sem superusuário e sem BYPASSRLS, então o RLS vale de verdade.
set -e
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
     -v senha="$FSK_APP_SENHA" -v banco="$POSTGRES_DB" <<'SQL'
CREATE ROLE fsk_app LOGIN PASSWORD :'senha' NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
GRANT CONNECT ON DATABASE :"banco" TO fsk_app;
SQL
