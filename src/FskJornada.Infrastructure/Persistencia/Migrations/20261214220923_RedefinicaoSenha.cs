using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class RedefinicaoSenha : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "redefinicao_senha",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    gerado_por = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_redefinicao_senha", x => x.id);
                    table.ForeignKey(
                        name: "fk_redefinicao_senha_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalSchema: "core",
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_redefinicao_senha_token_hash",
                schema: "core",
                table: "redefinicao_senha",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_redefinicao_senha_usuario_id_criado_em",
                schema: "core",
                table: "redefinicao_senha",
                columns: new[] { "usuario_id", "criado_em" });

            // Sem RLS: o pedido é anônimo (tela de login) e o usuário é o mesmo em todas as empresas.
            // A API só lê pelo hash do token ou pelo usuário; não apaga (o histórico fica).
            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE ON core.redefinicao_senha TO fsk_app;
                REVOKE DELETE, TRUNCATE ON core.redefinicao_senha FROM fsk_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "redefinicao_senha",
                schema: "core");
        }
    }
}
