-- FSK Jornada: função de suporte para listar usuários e a situação do acesso de cada um.
-- Rode UMA vez no HeidiSQL (ou SQL Editor do Neon), conectado ao banco fsk_jornada com o usuário fsk_owner.
-- Depois, para consultar:   SELECT * FROM suporte.usuarios();
--
-- A senha NÃO aparece: o banco só guarda o hash (PBKDF2), que não pode ser revertido. A coluna
-- "senha" diz se o hash está no formato que a API aceita.
-- As tabelas de vínculo, colaborador e convite têm RLS forçado: a função percorre empresa por
-- empresa, informando app.tenant_id, do mesmo jeito que a API faz.
-- Não é dada permissão ao fsk_app: a API não usa esta função.

CREATE SCHEMA IF NOT EXISTS suporte;

CREATE OR REPLACE FUNCTION suporte.usuarios()
RETURNS TABLE (
    empresa        text,
    nome           text,
    email          text,
    perfis         text,
    colaborador    text,
    situacao       text,
    senha          text,
    super_admin    boolean,
    ultimo_login   timestamptz,
    tentativas     int,
    bloqueado_ate  timestamptz
)
LANGUAGE plpgsql
AS $fn$
DECLARE
    t        record;
    vistos   uuid[] := '{}';
BEGIN
    FOR t IN SELECT id, coalesce(nome_fantasia, razao_social) AS nome FROM core.tenant ORDER BY 2 LOOP
        PERFORM set_config('app.tenant_id', t.id::text, true);

        -- Usuários com acesso a esta empresa.
        RETURN QUERY
        SELECT t.nome::text,
               u.nome::text,
               u.email::text,
               array_to_string(ut.perfis, ', ')::text,
               c.nome::text,
               (CASE
                   WHEN NOT u.ativo THEN 'usuário inativo'
                   WHEN NOT ut.ativo THEN 'acesso a esta empresa desativado'
                   WHEN u.bloqueado_ate > now() THEN 'bloqueado (senhas erradas)'
                   WHEN ut.colaborador_id IS NULL THEN 'ativo, sem colaborador (não bate ponto)'
                   ELSE 'ativo'
                END)::text,
               (CASE
                   WHEN u.senha_hash IS NULL OR u.senha_hash = '' THEN 'não definida'
                   WHEN u.senha_hash LIKE 'AQAAAA%' AND length(u.senha_hash) >= 60 THEN 'ok (hash)'
                   ELSE 'INVÁLIDA: não é hash, login sempre falha'
                END)::text,
               u.eh_super_admin,
               u.ultimo_login_em,
               u.tentativas_falhas,
               u.bloqueado_ate
        FROM core.usuario_tenant ut
        JOIN core.usuario u ON u.id = ut.usuario_id
        LEFT JOIN core.colaborador c ON c.id = ut.colaborador_id
        WHERE ut.tenant_id = t.id;

        vistos := vistos || ARRAY(SELECT ut.usuario_id FROM core.usuario_tenant ut WHERE ut.tenant_id = t.id);

        -- Convites ainda não aceitos nem cancelados.
        RETURN QUERY
        SELECT t.nome::text,
               cv.nome::text,
               cv.email::text,
               array_to_string(cv.perfis, ', ')::text,
               c.nome::text,
               (CASE WHEN cv.expira_em < now() THEN 'convite vencido em ' ELSE 'convite pendente até ' END
                    || to_char(cv.expira_em AT TIME ZONE 'America/Sao_Paulo', 'DD/MM/YYYY HH24:MI'))::text,
               'aguardando aceite'::text,
               false,
               NULL::timestamptz,
               NULL::int,
               NULL::timestamptz
        FROM core.convite cv
        LEFT JOIN core.colaborador c ON c.id = cv.colaborador_id
        WHERE cv.tenant_id = t.id AND cv.aceito_em IS NULL AND cv.cancelado_em IS NULL;
    END LOOP;

    PERFORM set_config('app.tenant_id', '', true);

    -- Usuários sem acesso a nenhuma empresa.
    RETURN QUERY
    SELECT '(nenhuma)'::text, u.nome::text, u.email::text, ''::text, NULL::text,
           (CASE WHEN u.ativo THEN 'sem empresa (não consegue entrar)' ELSE 'usuário inativo' END)::text,
           (CASE
               WHEN u.senha_hash IS NULL OR u.senha_hash = '' THEN 'não definida'
               WHEN u.senha_hash LIKE 'AQAAAA%' AND length(u.senha_hash) >= 60 THEN 'ok (hash)'
               ELSE 'INVÁLIDA: não é hash, login sempre falha'
            END)::text,
           u.eh_super_admin, u.ultimo_login_em, u.tentativas_falhas, u.bloqueado_ate
    FROM core.usuario u
    WHERE NOT (u.id = ANY (vistos));
END;
$fn$;

REVOKE ALL ON FUNCTION suporte.usuarios() FROM PUBLIC;

-- Exemplos:
--   SELECT * FROM suporte.usuarios();
--   SELECT * FROM suporte.usuarios() WHERE email LIKE 'ffirmino%';
--   SELECT * FROM suporte.usuarios() WHERE senha <> 'ok (hash)' OR situacao <> 'ativo';
