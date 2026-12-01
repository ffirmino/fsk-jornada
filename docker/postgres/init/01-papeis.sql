-- Executado só na primeira subida do volume.
-- A API conecta como fsk_app: sem superusuário e sem BYPASSRLS, então o RLS vale de verdade.
CREATE ROLE fsk_app LOGIN PASSWORD 'fsk_app_dev' NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
GRANT CONNECT ON DATABASE fsk_jornada TO fsk_app;
