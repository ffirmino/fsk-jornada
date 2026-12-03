using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Afd : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "marcacao_afd",
                schema: "ponto",
                columns: table => new
                {
                    marcacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nsr = table.Column<long>(type: "bigint", nullable: false),
                    campos = table.Column<string>(type: "character(73)", fixedLength: true, maxLength: 73, nullable: false),
                    hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marcacao_afd", x => x.marcacao_id);
                    table.ForeignKey(
                        name: "fk_marcacao_afd_marcacoes_marcacao_id",
                        column: x => x.marcacao_id,
                        principalSchema: "ponto",
                        principalTable: "marcacao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_marcacao_afd_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_marcacao_afd_tenant_id_nsr",
                schema: "ponto",
                table: "marcacao_afd",
                columns: new[] { "tenant_id", "nsr" },
                unique: true);

            migrationBuilder.Sql(SqlSeguranca.AfdUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.AfdDown);
            migrationBuilder.DropTable(
                name: "marcacao_afd",
                schema: "ponto");
        }
    }
}
