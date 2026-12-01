using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class SegurancaRls : Migration
    {
        /// <summary>
        /// Segunda barreira de isolamento entre empresas (a primeira é o filtro global do EF).
        /// A aplicação conecta como fsk_app: sem superusuário, sem BYPASSRLS e sem DDL.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.Up);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.Down);
        }
    }
}
