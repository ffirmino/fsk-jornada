namespace FskJornada.Infrastructure.Persistencia.Migrations;

/// <summary>SQL da migration SegurancaRls, separado para ficar legível e revisável.</summary>
internal static class SqlSeguranca
{
    // Tabelas com tenant_id e política padrão "só a empresa ativa".
    private static readonly string[] TabelasDoTenant = ["core.estabelecimento", "core.equipe", "core.colaborador"];

    public static string Up => $$"""
        -- Papel da aplicação. Em produção/dev o LOGIN e a senha são definidos fora da migration
        -- (docker/init ou provisionamento); aqui só garantimos que o papel existe.
        DO $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'fsk_app') THEN
                CREATE ROLE fsk_app NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
            END IF;
        END $$;

        CREATE SCHEMA IF NOT EXISTS app;

        CREATE OR REPLACE FUNCTION app.tenant_atual() RETURNS uuid
            LANGUAGE sql STABLE AS
            $f$ SELECT nullif(current_setting('app.tenant_id', true), '')::uuid $f$;

        CREATE OR REPLACE FUNCTION app.usuario_atual() RETURNS uuid
            LANGUAGE sql STABLE AS
            $f$ SELECT nullif(current_setting('app.usuario_id', true), '')::uuid $f$;

        GRANT USAGE ON SCHEMA app, core, auditoria TO fsk_app;
        GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA app TO fsk_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA core TO fsk_app;
        ALTER DEFAULT PRIVILEGES IN SCHEMA core GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO fsk_app;

        -- Auditoria é append-only para a aplicação.
        GRANT SELECT, INSERT ON auditoria.audit_log TO fsk_app;
        GRANT USAGE ON ALL SEQUENCES IN SCHEMA auditoria TO fsk_app;

        {{string.Join("\n", TabelasDoTenant.Select(PoliticaTenant))}}

        -- Vínculo usuário x empresa: visível na empresa ativa ou para o próprio usuário
        -- (necessário para listar as empresas dele no login).
        ALTER TABLE core.usuario_tenant ENABLE ROW LEVEL SECURITY;
        ALTER TABLE core.usuario_tenant FORCE ROW LEVEL SECURITY;
        CREATE POLICY isolamento_tenant ON core.usuario_tenant
            USING (tenant_id = app.tenant_atual() OR usuario_id = app.usuario_atual())
            WITH CHECK (tenant_id = app.tenant_atual());

        -- Auditoria: com empresa ativa, só as linhas dela; sem empresa (ex.: falha de login), só as
        -- linhas sem empresa. O SELECT precisa casar com o INSERT por causa do RETURNING do EF.
        ALTER TABLE auditoria.audit_log ENABLE ROW LEVEL SECURITY;
        ALTER TABLE auditoria.audit_log FORCE ROW LEVEL SECURITY;
        CREATE POLICY leitura_tenant ON auditoria.audit_log FOR SELECT
            USING (tenant_id IS NOT DISTINCT FROM app.tenant_atual());
        CREATE POLICY escrita_tenant ON auditoria.audit_log FOR INSERT
            WITH CHECK (tenant_id IS NOT DISTINCT FROM app.tenant_atual());
        """;

    public static string Down => """
        DROP POLICY IF EXISTS escrita_tenant ON auditoria.audit_log;
        DROP POLICY IF EXISTS leitura_tenant ON auditoria.audit_log;
        ALTER TABLE auditoria.audit_log DISABLE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS isolamento_tenant ON core.usuario_tenant;
        ALTER TABLE core.usuario_tenant DISABLE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS isolamento_tenant ON core.estabelecimento;
        ALTER TABLE core.estabelecimento DISABLE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS isolamento_tenant ON core.equipe;
        ALTER TABLE core.equipe DISABLE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS isolamento_tenant ON core.colaborador;
        ALTER TABLE core.colaborador DISABLE ROW LEVEL SECURITY;
        DROP FUNCTION IF EXISTS app.usuario_atual();
        DROP FUNCTION IF EXISTS app.tenant_atual();
        """;

    /// <summary>Bloco 2b: schema ponto (jornada, feriado) com RLS e convite (sem RLS: o aceite é anônimo
    /// e localiza o convite pelo hash do token; o filtro do EF continua isolando a listagem).</summary>
    public static string PontoUp => $$"""
        GRANT USAGE ON SCHEMA ponto TO fsk_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA ponto TO fsk_app;
        ALTER DEFAULT PRIVILEGES IN SCHEMA ponto GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO fsk_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON core.convite TO fsk_app;

        {{PoliticaTenant("ponto.jornada")}}
        {{PoliticaTenant("ponto.feriado")}}
        """;

    public static string PontoDown => """
        DROP POLICY IF EXISTS isolamento_tenant ON ponto.feriado;
        DROP POLICY IF EXISTS isolamento_tenant ON ponto.jornada;
        """;

    /// <summary>Bloco 3: marcações imutáveis. Três travas independentes: o app só tem SELECT/INSERT,
    /// um trigger recusa UPDATE/DELETE até para o dono, e o hash encadeado denuncia qualquer edição
    /// feita por fora (ex.: superusuário desligando o trigger).</summary>
    public static string MarcacaoUp => $$"""
        CREATE TABLE ponto.nsr_controle (
            tenant_id uuid PRIMARY KEY REFERENCES core.tenant (id) ON DELETE RESTRICT,
            ultimo bigint NOT NULL
        );
        GRANT SELECT, INSERT, UPDATE ON ponto.nsr_controle TO fsk_app;
        {{PoliticaTenant("ponto.nsr_controle")}}

        REVOKE UPDATE, DELETE, TRUNCATE ON ponto.marcacao FROM fsk_app;
        GRANT SELECT, INSERT ON ponto.marcacao TO fsk_app;
        {{PoliticaTenant("ponto.marcacao")}}

        CREATE OR REPLACE FUNCTION ponto.marcacao_imutavel() RETURNS trigger LANGUAGE plpgsql AS
        $f$ BEGIN
            RAISE EXCEPTION 'Marcações de ponto são imutáveis (%). Correções são feitas por ajuste.', TG_OP
                USING ERRCODE = 'insufficient_privilege';
        END $f$;
        CREATE TRIGGER marcacao_imutavel BEFORE UPDATE OR DELETE ON ponto.marcacao
            FOR EACH ROW EXECUTE FUNCTION ponto.marcacao_imutavel();
        CREATE TRIGGER marcacao_sem_truncate BEFORE TRUNCATE ON ponto.marcacao
            FOR EACH STATEMENT EXECUTE FUNCTION ponto.marcacao_imutavel();

        GRANT SELECT, INSERT, UPDATE, DELETE ON core.dispositivo TO fsk_app;
        {{PoliticaTenant("core.dispositivo")}}
        """;

    public static string MarcacaoDown => """
        DROP TRIGGER IF EXISTS marcacao_sem_truncate ON ponto.marcacao;
        DROP TRIGGER IF EXISTS marcacao_imutavel ON ponto.marcacao;
        DROP FUNCTION IF EXISTS ponto.marcacao_imutavel();
        DROP POLICY IF EXISTS isolamento_tenant ON core.dispositivo;
        DROP POLICY IF EXISTS isolamento_tenant ON ponto.marcacao;
        DROP TABLE IF EXISTS ponto.nsr_controle;
        """;

    /// <summary>Bloco 5: ajustes, períodos e fotos do espelho. Histórico e fotos são só INSERT;
    /// os motivos padrão entram para as empresas que já existem.</summary>
    public static string AjustesUp => $$"""
        GRANT SELECT, INSERT, UPDATE ON ponto.motivo_ajuste, ponto.ajuste, ponto.periodo_apuracao TO fsk_app;
        REVOKE DELETE ON ponto.motivo_ajuste, ponto.ajuste, ponto.periodo_apuracao FROM fsk_app;
        REVOKE UPDATE, DELETE, TRUNCATE ON ponto.ajuste_evento, ponto.espelho_fechado FROM fsk_app;
        GRANT SELECT, INSERT ON ponto.ajuste_evento, ponto.espelho_fechado TO fsk_app;
        {{PoliticaTenant("ponto.motivo_ajuste")}}
        {{PoliticaTenant("ponto.ajuste")}}
        {{PoliticaTenant("ponto.ajuste_evento")}}
        {{PoliticaTenant("ponto.periodo_apuracao")}}
        {{PoliticaTenant("ponto.espelho_fechado")}}

        INSERT INTO ponto.motivo_ajuste (id, tenant_id, descricao, tipos_permitidos, exige_anexo, ativo, criado_em)
        SELECT gen_random_uuid(), t.id, m.descricao, m.tipos, m.anexo, true, now()
        FROM core.tenant t
        CROSS JOIN (VALUES
            ('Esquecimento de marcação', 1, false),
            ('Falha no equipamento ou no sistema', 3, false),
            ('Trabalho externo ou viagem', 5, false),
            ('Marcação indevida ou em duplicidade', 2, false),
            ('Atestado médico', 4, true),
            ('Declaração de comparecimento', 4, true),
            ('Folga concedida pela empresa', 4, false),
            ('Outros', 7, false)) AS m(descricao, tipos, anexo);
        """;

    public static string AjustesDown => """
        DROP POLICY IF EXISTS isolamento_tenant ON ponto.espelho_fechado;
        DROP POLICY IF EXISTS isolamento_tenant ON ponto.periodo_apuracao;
        DROP POLICY IF EXISTS isolamento_tenant ON ponto.ajuste_evento;
        DROP POLICY IF EXISTS isolamento_tenant ON ponto.ajuste;
        DROP POLICY IF EXISTS isolamento_tenant ON ponto.motivo_ajuste;
        """;

    private static string PoliticaTenant(string tabela) => $"""
        ALTER TABLE {tabela} ENABLE ROW LEVEL SECURITY;
        ALTER TABLE {tabela} FORCE ROW LEVEL SECURITY;
        CREATE POLICY isolamento_tenant ON {tabela}
            USING (tenant_id = app.tenant_atual())
            WITH CHECK (tenant_id = app.tenant_atual());
        """;
}
