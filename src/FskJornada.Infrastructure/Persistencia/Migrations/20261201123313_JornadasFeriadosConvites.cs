using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class JornadasFeriadosConvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ponto");

            migrationBuilder.AddColumn<Guid>(
                name: "jornada_id",
                schema: "core",
                table: "colaborador",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "convite",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    perfis = table.Column<string[]>(type: "text[]", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    aceito_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_convite", x => x.id);
                    table.ForeignKey(
                        name: "fk_convite_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_convite_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_convite_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalSchema: "core",
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "feriado",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    descricao = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    abrangencia = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recorrente = table.Column<bool>(type: "boolean", nullable: false),
                    estabelecimento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feriado", x => x.id);
                    table.ForeignKey(
                        name: "fk_feriado_estabelecimento_estabelecimento_id",
                        column: x => x.estabelecimento_id,
                        principalSchema: "core",
                        principalTable: "estabelecimento",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_feriado_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "jornada",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    carga_semanal_min = table.Column<int>(type: "integer", nullable: false),
                    tolerancia_marcacao_min = table.Column<int>(type: "integer", nullable: false),
                    tolerancia_diaria_min = table.Column<int>(type: "integer", nullable: false),
                    modo_hora_extra = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    hora_extra_apos = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    perc_he_util = table.Column<int>(type: "integer", nullable: false),
                    perc_he_domingo_feriado = table.Column<int>(type: "integer", nullable: false),
                    noturno_inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    noturno_fim = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    perc_noturno = table.Column<int>(type: "integer", nullable: false),
                    usa_banco_horas = table.Column<bool>(type: "boolean", nullable: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dias = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_jornada", x => x.id);
                    table.ForeignKey(
                        name: "fk_jornada_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_jornada_id",
                schema: "core",
                table: "colaborador",
                column: "jornada_id");

            migrationBuilder.CreateIndex(
                name: "ix_convite_colaborador_id",
                schema: "core",
                table: "convite",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_convite_tenant_id",
                schema: "core",
                table: "convite",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_convite_tenant_id_email",
                schema: "core",
                table: "convite",
                columns: new[] { "tenant_id", "email" });

            migrationBuilder.CreateIndex(
                name: "ix_convite_token_hash",
                schema: "core",
                table: "convite",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_convite_usuario_id",
                schema: "core",
                table: "convite",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_feriado_estabelecimento_id",
                schema: "ponto",
                table: "feriado",
                column: "estabelecimento_id");

            migrationBuilder.CreateIndex(
                name: "ix_feriado_tenant_id",
                schema: "ponto",
                table: "feriado",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_feriado_tenant_id_data",
                schema: "ponto",
                table: "feriado",
                columns: new[] { "tenant_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_jornada_tenant_id",
                schema: "ponto",
                table: "jornada",
                column: "tenant_id");

            migrationBuilder.AddForeignKey(
                name: "fk_colaborador_jornadas_jornada_id",
                schema: "core",
                table: "colaborador",
                column: "jornada_id",
                principalSchema: "ponto",
                principalTable: "jornada",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql(SqlSeguranca.PontoUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.PontoDown);

            migrationBuilder.DropForeignKey(
                name: "fk_colaborador_jornadas_jornada_id",
                schema: "core",
                table: "colaborador");

            migrationBuilder.DropTable(
                name: "convite",
                schema: "core");

            migrationBuilder.DropTable(
                name: "feriado",
                schema: "ponto");

            migrationBuilder.DropTable(
                name: "jornada",
                schema: "ponto");

            migrationBuilder.DropIndex(
                name: "ix_colaborador_jornada_id",
                schema: "core",
                table: "colaborador");

            migrationBuilder.DropColumn(
                name: "jornada_id",
                schema: "core",
                table: "colaborador");
        }
    }
}
