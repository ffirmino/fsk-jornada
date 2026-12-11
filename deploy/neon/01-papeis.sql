-- FSK Jornada no Neon: usuários e banco. Rode UMA vez no SQL Editor do Neon, conectado ao banco "neondb"
-- com o usuário dono do projeto (neondb_owner). Veja DEPLOY.md, seção "Publicação gratuita".
--
-- Antes de rodar, troque as duas senhas. O Neon recusa senha "fraca" (erro "insecure password"):
-- use 40 caracteres com especiais. Gere cada uma no PowerShell:
--   $c = [char[]]'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789-_.!@#%*'
--   -join (1..40 | % { $c[(Get-Random -Max $c.Length)] })
-- Sem ; = aspas ou espaço, que quebrariam a connection string. Aqui no SQL a senha vai entre aspas simples;
-- na connection string do Render vai sem aspas.
-- Se der erro no meio, os usuários podem já existir: troque a senha com ALTER ROLE fsk_owner PASSWORD '...'
-- (idem fsk_app) e rode o resto. Trocou a senha aqui? Troque também no Render, nas duas connection strings.
--
-- IMPORTANTE: crie fsk_app por SQL, como abaixo, e não pela tela "Roles" do Neon. Os usuários criados pela
-- tela entram no grupo neon_superuser, que ignora o RLS — e o RLS é o que separa uma empresa da outra.

-- Dono do banco: roda as migrations (a API usa esta conexão só na partida).
CREATE ROLE fsk_owner LOGIN PASSWORD 'TROQUE_SENHA_DONO';

-- Usuário da API: sem superusuário e sem BYPASSRLS, então o RLS vale de verdade.
CREATE ROLE fsk_app LOGIN PASSWORD 'TROQUE_SENHA_APP' NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;

-- Para criar um banco com outro dono, o neondb_owner precisa poder assumir esse papel.
GRANT fsk_owner TO neondb_owner;

CREATE DATABASE fsk_jornada OWNER fsk_owner;
GRANT CONNECT ON DATABASE fsk_jornada TO fsk_app;

-- Conferência: as duas linhas devem mostrar bypass_rls = false e grupo_neon_superuser = false.
SELECT rolname,
       rolbypassrls AS bypass_rls,
       pg_has_role(rolname, 'neon_superuser', 'MEMBER') AS grupo_neon_superuser
FROM pg_roles
WHERE rolname IN ('fsk_owner', 'fsk_app');
