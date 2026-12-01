using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "auditoria");

            migrationBuilder.EnsureSchema(
                name: "core");

            migrationBuilder.CreateTable(
                name: "audit_log",
                schema: "auditoria",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    acao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    entidade = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    entidade_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    antes = table.Column<string>(type: "jsonb", nullable: true),
                    depois = table.Column<string>(type: "jsonb", nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tenant",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    razao_social = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    nome_fantasia = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    cnpj = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    fuso_horario = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    regime_tributario = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    exige_homologacao_individual = table.Column<bool>(type: "boolean", nullable: false),
                    tema_primaria = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    tema_destaque = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "usuario",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    senha_hash = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    eh_super_admin = table.Column<bool>(type: "boolean", nullable: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ultimo_login_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    bloqueado_ate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    tema_preferido = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuario", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "estabelecimento",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tipo_documento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    documento = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    endereco = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    latitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    longitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    raio_metros = table.Column<int>(type: "integer", nullable: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_estabelecimento", x => x.id);
                    table.ForeignKey(
                        name: "fk_estabelecimento_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "colaborador",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cpf = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    matricula = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    cargo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    estabelecimento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    equipe_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tipo_vinculo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    data_admissao = table.Column<DateOnly>(type: "date", nullable: false),
                    data_desligamento = table.Column<DateOnly>(type: "date", nullable: true),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_colaborador", x => x.id);
                    table.ForeignKey(
                        name: "fk_colaborador_estabelecimentos_estabelecimento_id",
                        column: x => x.estabelecimento_id,
                        principalSchema: "core",
                        principalTable: "estabelecimento",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_colaborador_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_colaborador_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalSchema: "core",
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "equipe",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    equipe_pai_id = table.Column<Guid>(type: "uuid", nullable: true),
                    gestor_colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_equipe", x => x.id);
                    table.ForeignKey(
                        name: "fk_equipe_colaborador_gestor_colaborador_id",
                        column: x => x.gestor_colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_equipe_equipe_equipe_pai_id",
                        column: x => x.equipe_pai_id,
                        principalSchema: "core",
                        principalTable: "equipe",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_equipe_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "usuario_tenant",
                schema: "core",
                columns: table => new
                {
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    perfis = table.Column<string[]>(type: "text[]", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ativo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuario_tenant", x => new { x.usuario_id, x.tenant_id });
                    table.ForeignKey(
                        name: "fk_usuario_tenant_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_usuario_tenant_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_usuario_tenant_usuario_usuario_id",
                        column: x => x.usuario_id,
                        principalSchema: "core",
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_criado_em",
                schema: "auditoria",
                table: "audit_log",
                column: "criado_em");

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_tenant_id_entidade_entidade_id",
                schema: "auditoria",
                table: "audit_log",
                columns: new[] { "tenant_id", "entidade", "entidade_id" });

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_equipe_id",
                schema: "core",
                table: "colaborador",
                column: "equipe_id");

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_estabelecimento_id",
                schema: "core",
                table: "colaborador",
                column: "estabelecimento_id");

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_tenant_id",
                schema: "core",
                table: "colaborador",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_tenant_id_cpf",
                schema: "core",
                table: "colaborador",
                columns: new[] { "tenant_id", "cpf" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_usuario_id",
                schema: "core",
                table: "colaborador",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_equipe_equipe_pai_id",
                schema: "core",
                table: "equipe",
                column: "equipe_pai_id");

            migrationBuilder.CreateIndex(
                name: "ix_equipe_gestor_colaborador_id",
                schema: "core",
                table: "equipe",
                column: "gestor_colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_equipe_tenant_id",
                schema: "core",
                table: "equipe",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_estabelecimento_tenant_id",
                schema: "core",
                table: "estabelecimento",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_tenant_cnpj",
                schema: "core",
                table: "tenant",
                column: "cnpj",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_usuario_email",
                schema: "core",
                table: "usuario",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_usuario_tenant_colaborador_id",
                schema: "core",
                table: "usuario_tenant",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_usuario_tenant_tenant_id",
                schema: "core",
                table: "usuario_tenant",
                column: "tenant_id");

            migrationBuilder.AddForeignKey(
                name: "fk_colaborador_equipes_equipe_id",
                schema: "core",
                table: "colaborador",
                column: "equipe_id",
                principalSchema: "core",
                principalTable: "equipe",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_colaborador_equipes_equipe_id",
                schema: "core",
                table: "colaborador");

            migrationBuilder.DropTable(
                name: "audit_log",
                schema: "auditoria");

            migrationBuilder.DropTable(
                name: "usuario_tenant",
                schema: "core");

            migrationBuilder.DropTable(
                name: "equipe",
                schema: "core");

            migrationBuilder.DropTable(
                name: "colaborador",
                schema: "core");

            migrationBuilder.DropTable(
                name: "estabelecimento",
                schema: "core");

            migrationBuilder.DropTable(
                name: "usuario",
                schema: "core");

            migrationBuilder.DropTable(
                name: "tenant",
                schema: "core");
        }
    }
}
