using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Contabilidade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "contabilidade_config",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    escritorio = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    emails = table.Column<string>(type: "character varying(1300)", maxLength: 1300, nullable: false),
                    sistema = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    formato_horas = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    codigo_empresa = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    rubricas = table.Column<string>(type: "jsonb", nullable: false),
                    enviar_ao_fechar = table.Column<bool>(type: "boolean", nullable: false),
                    validade_link_dias = table.Column<int>(type: "integer", nullable: false),
                    incluir_atestados = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contabilidade_config", x => x.id);
                    table.ForeignKey(
                        name: "fk_contabilidade_config_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "envio_contabilidade",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    numero_fechamento = table.Column<int>(type: "integer", nullable: false),
                    empresa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    escritorio = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    destinatarios = table.Column<string>(type: "character varying(1300)", maxLength: 1300, nullable: false),
                    solicitado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    automatico = table.Column<bool>(type: "boolean", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    erro = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    arquivo_caminho = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    arquivo_tamanho = table.Column<long>(type: "bigint", nullable: false),
                    arquivo_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    conteudo = table.Column<string>(type: "jsonb", nullable: false),
                    enviado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    downloads = table.Column<int>(type: "integer", nullable: false),
                    ultimo_download_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmado_por = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_envio_contabilidade", x => x.id);
                    table.ForeignKey(
                        name: "fk_envio_contabilidade_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "download_pacote",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    envio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_download_pacote", x => x.id);
                    table.ForeignKey(
                        name: "fk_download_pacote_envios_contabilidade_envio_id",
                        column: x => x.envio_id,
                        principalSchema: "core",
                        principalTable: "envio_contabilidade",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_download_pacote_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_contabilidade_config_tenant",
                schema: "core",
                table: "contabilidade_config",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_download_pacote_envio_id",
                schema: "core",
                table: "download_pacote",
                column: "envio_id");

            migrationBuilder.CreateIndex(
                name: "ix_download_pacote_tenant_id",
                schema: "core",
                table: "download_pacote",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_envio_contabilidade_tenant_id",
                schema: "core",
                table: "envio_contabilidade",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_envio_contabilidade_tenant_id_competencia",
                schema: "core",
                table: "envio_contabilidade",
                columns: new[] { "tenant_id", "competencia" });

            migrationBuilder.CreateIndex(
                name: "ix_envio_contabilidade_token_hash",
                schema: "core",
                table: "envio_contabilidade",
                column: "token_hash",
                unique: true);

            migrationBuilder.Sql(SqlSeguranca.ContabilidadeUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.ContabilidadeDown);
            migrationBuilder.DropTable(
                name: "contabilidade_config",
                schema: "core");

            migrationBuilder.DropTable(
                name: "download_pacote",
                schema: "core");

            migrationBuilder.DropTable(
                name: "envio_contabilidade",
                schema: "core");
        }
    }
}
