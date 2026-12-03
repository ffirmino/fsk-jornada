using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class BancoHoras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "banco_horas_ativo",
                schema: "core",
                table: "tenant",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "banco_horas_prazo_meses",
                schema: "core",
                table: "tenant",
                type: "integer",
                nullable: false,
                defaultValue: 6);

            migrationBuilder.CreateTable(
                name: "movimento_banco",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    minutos = table.Column<int>(type: "integer", nullable: false),
                    descricao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    competencia_folha = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    vencimento = table.Column<DateOnly>(type: "date", nullable: true),
                    periodo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lancado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    lancado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_movimento_banco", x => x.id);
                    table.ForeignKey(
                        name: "fk_movimento_banco_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_movimento_banco_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimento_banco_colaborador_id_data",
                schema: "ponto",
                table: "movimento_banco",
                columns: new[] { "colaborador_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_movimento_banco_periodo_id_colaborador_id",
                schema: "ponto",
                table: "movimento_banco",
                columns: new[] { "periodo_id", "colaborador_id" },
                unique: true,
                filter: "tipo = 'Apuracao'");

            migrationBuilder.CreateIndex(
                name: "ix_movimento_banco_tenant_id",
                schema: "ponto",
                table: "movimento_banco",
                column: "tenant_id");
            migrationBuilder.Sql(SqlSeguranca.BancoHorasUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.BancoHorasDown);

            migrationBuilder.DropTable(
                name: "movimento_banco",
                schema: "ponto");

            migrationBuilder.DropColumn(
                name: "banco_horas_ativo",
                schema: "core",
                table: "tenant");

            migrationBuilder.DropColumn(
                name: "banco_horas_prazo_meses",
                schema: "core",
                table: "tenant");
        }
    }
}
