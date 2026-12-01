using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Administracao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "proposta_tabela_legal",
                schema: "calculo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    vigencia_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    dados = table.Column<string>(type: "jsonb", nullable: false),
                    fonte = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    origem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    diferencas = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decidida_por = table.Column<Guid>(type: "uuid", nullable: true),
                    decidida_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_proposta_tabela_legal", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "verificacao_cadeia",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    executada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    colaboradores = table.Column<int>(type: "integer", nullable: false),
                    marcacoes = table.Column<long>(type: "bigint", nullable: false),
                    falhas = table.Column<string>(type: "jsonb", nullable: false),
                    quantidade_falhas = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_verificacao_cadeia", x => x.id);
                    table.ForeignKey(
                        name: "fk_verificacao_cadeia_tenant_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_proposta_tabela_legal_status",
                schema: "calculo",
                table: "proposta_tabela_legal",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_verificacao_cadeia_tenant_id",
                schema: "ponto",
                table: "verificacao_cadeia",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_verificacao_cadeia_tenant_id_executada_em",
                schema: "ponto",
                table: "verificacao_cadeia",
                columns: new[] { "tenant_id", "executada_em" });
            migrationBuilder.Sql(SqlSeguranca.AdministracaoUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.AdministracaoDown);
            migrationBuilder.DropTable(
                name: "proposta_tabela_legal",
                schema: "calculo");

            migrationBuilder.DropTable(
                name: "verificacao_cadeia",
                schema: "ponto");
        }
    }
}
