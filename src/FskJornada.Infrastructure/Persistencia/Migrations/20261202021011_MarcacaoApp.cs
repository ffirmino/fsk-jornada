using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class MarcacaoApp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "autenticador",
                schema: "ponto",
                table: "marcacao",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "biometria_ok",
                schema: "ponto",
                table: "marcacao",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "gps_simulado",
                schema: "ponto",
                table: "marcacao",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "offline",
                schema: "ponto",
                table: "marcacao",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "recebida_em",
                schema: "ponto",
                table: "marcacao",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "autenticador",
                schema: "ponto",
                table: "marcacao");

            migrationBuilder.DropColumn(
                name: "biometria_ok",
                schema: "ponto",
                table: "marcacao");

            migrationBuilder.DropColumn(
                name: "gps_simulado",
                schema: "ponto",
                table: "marcacao");

            migrationBuilder.DropColumn(
                name: "offline",
                schema: "ponto",
                table: "marcacao");

            migrationBuilder.DropColumn(
                name: "recebida_em",
                schema: "ponto",
                table: "marcacao");
        }
    }
}
