using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Selfies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "selfie_modo",
                schema: "core",
                table: "tenant",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Desligada");

            migrationBuilder.AddColumn<int>(
                name: "selfie_retencao_dias",
                schema: "core",
                table: "tenant",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.AddColumn<string>(
                name: "selfie_hash",
                schema: "ponto",
                table: "marcacao",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "selfie_marcacao",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    marcacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    caminho = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    tamanho = table.Column<int>(type: "integer", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expurgada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_selfie_marcacao", x => x.id);
                    table.ForeignKey(
                        name: "fk_selfie_marcacao_marcacao_marcacao_id",
                        column: x => x.marcacao_id,
                        principalSchema: "ponto",
                        principalTable: "marcacao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_selfie_marcacao_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "acesso_selfie",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    selfie_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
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
                    table.PrimaryKey("pk_acesso_selfie", x => x.id);
                    table.ForeignKey(
                        name: "fk_acesso_selfie_selfies_selfie_id",
                        column: x => x.selfie_id,
                        principalSchema: "ponto",
                        principalTable: "selfie_marcacao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_acesso_selfie_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_acesso_selfie_selfie_id",
                schema: "ponto",
                table: "acesso_selfie",
                column: "selfie_id");

            migrationBuilder.CreateIndex(
                name: "ix_acesso_selfie_tenant_id",
                schema: "ponto",
                table: "acesso_selfie",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_selfie_marcacao_marcacao_id",
                schema: "ponto",
                table: "selfie_marcacao",
                column: "marcacao_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_selfie_marcacao_tenant_id",
                schema: "ponto",
                table: "selfie_marcacao",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_selfie_marcacao_tenant_id_criada_em",
                schema: "ponto",
                table: "selfie_marcacao",
                columns: new[] { "tenant_id", "criada_em" },
                filter: "expurgada_em IS NULL");

            migrationBuilder.Sql(SqlSeguranca.SelfiesUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.SelfiesDown);

            migrationBuilder.DropTable(
                name: "acesso_selfie",
                schema: "ponto");

            migrationBuilder.DropTable(
                name: "selfie_marcacao",
                schema: "ponto");

            migrationBuilder.DropColumn(
                name: "selfie_modo",
                schema: "core",
                table: "tenant");

            migrationBuilder.DropColumn(
                name: "selfie_retencao_dias",
                schema: "core",
                table: "tenant");

            migrationBuilder.DropColumn(
                name: "selfie_hash",
                schema: "ponto",
                table: "marcacao");
        }
    }
}
