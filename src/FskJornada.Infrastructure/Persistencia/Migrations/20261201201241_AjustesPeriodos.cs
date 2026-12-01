using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AjustesPeriodos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "dia_inicio_periodo",
                schema: "core",
                table: "tenant",
                type: "integer",
                nullable: false,
                defaultValue: 1); // mês civil para as empresas existentes

            migrationBuilder.CreateTable(
                name: "motivo_ajuste",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    descricao = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    tipos_permitidos = table.Column<int>(type: "integer", nullable: false),
                    exige_anexo = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_motivo_ajuste", x => x.id);
                    table.ForeignKey(
                        name: "fk_motivo_ajuste_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "periodo_apuracao",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    data_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    data_fim = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fechado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    fechado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    hash_fechamento = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    numero_fechamento = table.Column<int>(type: "integer", nullable: false),
                    motivo_reabertura = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    reaberto_por = table.Column<Guid>(type: "uuid", nullable: true),
                    reaberto_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_periodo_apuracao", x => x.id);
                    table.ForeignKey(
                        name: "fk_periodo_apuracao_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ajuste",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data_referencia = table.Column<DateOnly>(type: "date", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    marcacao_id = table.Column<Guid>(type: "uuid", nullable: true),
                    data_hora_proposta = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    abono_inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    abono_fim = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    motivo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    justificativa = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    solicitado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    solicitado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decidido_por = table.Column<Guid>(type: "uuid", nullable: true),
                    decidido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    comentario_decisao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    homologado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    homologado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    anexo_nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    anexo_tipo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    anexo_tamanho = table.Column<long>(type: "bigint", nullable: true),
                    anexo_caminho = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    anexo_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ajuste", x => x.id);
                    table.ForeignKey(
                        name: "fk_ajuste_colaboradores_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ajuste_marcacoes_marcacao_id",
                        column: x => x.marcacao_id,
                        principalSchema: "ponto",
                        principalTable: "marcacao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ajuste_motivos_ajuste_motivo_id",
                        column: x => x.motivo_id,
                        principalSchema: "ponto",
                        principalTable: "motivo_ajuste",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ajuste_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "espelho_fechado",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    periodo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_fechamento = table.Column<int>(type: "integer", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dados = table.Column<string>(type: "jsonb", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_espelho_fechado", x => x.id);
                    table.ForeignKey(
                        name: "fk_espelho_fechado_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_espelho_fechado_periodos_periodo_id",
                        column: x => x.periodo_id,
                        principalSchema: "ponto",
                        principalTable: "periodo_apuracao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_espelho_fechado_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ajuste_evento",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ajuste_id = table.Column<Guid>(type: "uuid", nullable: false),
                    de_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    para_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    acao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    perfil = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    comentario = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ajuste_evento", x => x.id);
                    table.ForeignKey(
                        name: "fk_ajuste_evento_ajuste_ajuste_id",
                        column: x => x.ajuste_id,
                        principalSchema: "ponto",
                        principalTable: "ajuste",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ajuste_evento_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_colaborador_id_data_referencia",
                schema: "ponto",
                table: "ajuste",
                columns: new[] { "colaborador_id", "data_referencia" });

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_marcacao_id",
                schema: "ponto",
                table: "ajuste",
                column: "marcacao_id");

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_motivo_id",
                schema: "ponto",
                table: "ajuste",
                column: "motivo_id");

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_tenant_id",
                schema: "ponto",
                table: "ajuste",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_tenant_id_status",
                schema: "ponto",
                table: "ajuste",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_evento_ajuste_id",
                schema: "ponto",
                table: "ajuste_evento",
                column: "ajuste_id");

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_evento_tenant_id",
                schema: "ponto",
                table: "ajuste_evento",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_espelho_fechado_colaborador_id",
                schema: "ponto",
                table: "espelho_fechado",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_espelho_fechado_periodo_id_numero_fechamento_colaborador_id",
                schema: "ponto",
                table: "espelho_fechado",
                columns: new[] { "periodo_id", "numero_fechamento", "colaborador_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_espelho_fechado_tenant_id",
                schema: "ponto",
                table: "espelho_fechado",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_motivo_ajuste_tenant_id",
                schema: "ponto",
                table: "motivo_ajuste",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_periodo_apuracao_tenant_id",
                schema: "ponto",
                table: "periodo_apuracao",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_periodo_apuracao_tenant_id_competencia",
                schema: "ponto",
                table: "periodo_apuracao",
                columns: new[] { "tenant_id", "competencia" },
                unique: true);

            migrationBuilder.Sql(SqlSeguranca.AjustesUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.AjustesDown);
            migrationBuilder.DropTable(
                name: "ajuste_evento",
                schema: "ponto");

            migrationBuilder.DropTable(
                name: "espelho_fechado",
                schema: "ponto");

            migrationBuilder.DropTable(
                name: "ajuste",
                schema: "ponto");

            migrationBuilder.DropTable(
                name: "periodo_apuracao",
                schema: "ponto");

            migrationBuilder.DropTable(
                name: "motivo_ajuste",
                schema: "ponto");

            migrationBuilder.DropColumn(
                name: "dia_inicio_periodo",
                schema: "core",
                table: "tenant");
        }
    }
}
