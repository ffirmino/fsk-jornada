using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Marcacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dispositivo",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ultimo_uso_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revogado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dispositivo", x => x.id);
                    table.ForeignKey(
                        name: "fk_dispositivo_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dispositivo_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "marcacao",
                schema: "ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nsr = table.Column<long>(type: "bigint", nullable: false),
                    data_hora_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fuso = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    dispositivo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    hostname = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    latitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    longitude = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    precisao_m = table.Column<int>(type: "integer", nullable: true),
                    fora_cerca = table.Column<bool>(type: "boolean", nullable: true),
                    distancia_m = table.Column<int>(type: "integer", nullable: true),
                    hora_dispositivo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    chave_idempotencia = table.Column<Guid>(type: "uuid", nullable: true),
                    hash_anterior = table.Column<byte[]>(type: "bytea", nullable: false),
                    hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marcacao", x => x.id);
                    table.ForeignKey(
                        name: "fk_marcacao_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_marcacao_dispositivo_dispositivo_id",
                        column: x => x.dispositivo_id,
                        principalSchema: "core",
                        principalTable: "dispositivo",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_marcacao_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dispositivo_colaborador_id",
                schema: "core",
                table: "dispositivo",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_dispositivo_tenant_id",
                schema: "core",
                table: "dispositivo",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_dispositivo_token_hash",
                schema: "core",
                table: "dispositivo",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_marcacao_colaborador_id_chave_idempotencia",
                schema: "ponto",
                table: "marcacao",
                columns: new[] { "colaborador_id", "chave_idempotencia" },
                unique: true,
                filter: "chave_idempotencia IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_marcacao_colaborador_id_data_hora_utc",
                schema: "ponto",
                table: "marcacao",
                columns: new[] { "colaborador_id", "data_hora_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_marcacao_dispositivo_id",
                schema: "ponto",
                table: "marcacao",
                column: "dispositivo_id");

            migrationBuilder.CreateIndex(
                name: "ix_marcacao_tenant_id",
                schema: "ponto",
                table: "marcacao",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_marcacao_tenant_id_nsr",
                schema: "ponto",
                table: "marcacao",
                columns: new[] { "tenant_id", "nsr" },
                unique: true);
            migrationBuilder.Sql(SqlSeguranca.MarcacaoUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.MarcacaoDown);

            migrationBuilder.DropTable(
                name: "marcacao",
                schema: "ponto");

            migrationBuilder.DropTable(
                name: "dispositivo",
                schema: "core");
        }
    }
}
