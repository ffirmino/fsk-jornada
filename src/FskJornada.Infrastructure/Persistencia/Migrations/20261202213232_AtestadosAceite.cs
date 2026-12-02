using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AtestadosAceite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "validar_atestado_com_ia",
                schema: "core",
                table: "tenant",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "aceite_espelho",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    periodo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_fechamento = table.Column<int>(type: "integer", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hash_espelho = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    respondido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aceite_espelho", x => x.id);
                    table.ForeignKey(
                        name: "fk_aceite_espelho_colaboradores_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aceite_espelho_periodos_periodo_id",
                        column: x => x.periodo_id,
                        principalSchema: "ponto",
                        principalTable: "periodo_apuracao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aceite_espelho_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "atestado",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enviado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    enviado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    fim = table.Column<DateOnly>(type: "date", nullable: false),
                    hora_inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    hora_fim = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    medico_nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    crm = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    arquivo_nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    arquivo_tipo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    arquivo_tamanho = table.Column<long>(type: "bigint", nullable: false),
                    arquivo_caminho = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    arquivo_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decidido_por = table.Column<Guid>(type: "uuid", nullable: true),
                    decidido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo_decisao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    resultado_ia = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    analise_ia = table.Column<string>(type: "jsonb", nullable: true),
                    modelo_ia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    avaliado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_atestado", x => x.id);
                    table.ForeignKey(
                        name: "fk_atestado_colaboradores_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_atestado_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aceite_espelho_colaborador_id",
                schema: "ponto",
                table: "aceite_espelho",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_aceite_espelho_periodo_id_numero_fechamento_colaborador_id",
                schema: "ponto",
                table: "aceite_espelho",
                columns: new[] { "periodo_id", "numero_fechamento", "colaborador_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_aceite_espelho_tenant_id",
                schema: "ponto",
                table: "aceite_espelho",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_atestado_colaborador_id_inicio",
                schema: "ponto",
                table: "atestado",
                columns: new[] { "colaborador_id", "inicio" });

            migrationBuilder.CreateIndex(
                name: "ix_atestado_tenant_id",
                schema: "ponto",
                table: "atestado",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_atestado_tenant_id_status",
                schema: "ponto",
                table: "atestado",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.Sql(SqlSeguranca.AtestadosAceiteUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.AtestadosAceiteDown);

            migrationBuilder.DropTable(
                name: "aceite_espelho",
                schema: "ponto");

            migrationBuilder.DropTable(
                name: "atestado",
                schema: "ponto");

            migrationBuilder.DropColumn(
                name: "validar_atestado_com_ia",
                schema: "core",
                table: "tenant");
        }
    }
}
