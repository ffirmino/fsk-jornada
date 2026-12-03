using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FskJornada.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Timesheet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "timesheet");

            migrationBuilder.CreateTable(
                name: "cliente",
                schema: "timesheet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cliente", x => x.id);
                    table.ForeignKey(
                        name: "fk_cliente_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "projeto",
                schema: "timesheet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    codigo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    faturavel = table.Column<bool>(type: "boolean", nullable: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projeto", x => x.id);
                    table.ForeignKey(
                        name: "fk_projeto_cliente_cliente_id",
                        column: x => x.cliente_id,
                        principalSchema: "timesheet",
                        principalTable: "cliente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_projeto_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lancamento_horas",
                schema: "timesheet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    projeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    minutos = table.Column<int>(type: "integer", nullable: false),
                    narrativa = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    faturavel = table.Column<bool>(type: "boolean", nullable: false),
                    lancado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    lancado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    alterado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    atualizado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lancamento_horas", x => x.id);
                    table.CheckConstraint("ck_lancamento_minutos", "minutos BETWEEN 1 AND 1440");
                    table.ForeignKey(
                        name: "fk_lancamento_horas_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalSchema: "core",
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lancamento_horas_projetos_projeto_id",
                        column: x => x.projeto_id,
                        principalSchema: "timesheet",
                        principalTable: "projeto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lancamento_horas_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "core",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cliente_tenant_id",
                schema: "timesheet",
                table: "cliente",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_cliente_tenant_id_nome",
                schema: "timesheet",
                table: "cliente",
                columns: new[] { "tenant_id", "nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_horas_colaborador_id_data",
                schema: "timesheet",
                table: "lancamento_horas",
                columns: new[] { "colaborador_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_horas_projeto_id",
                schema: "timesheet",
                table: "lancamento_horas",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_horas_tenant_id",
                schema: "timesheet",
                table: "lancamento_horas",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_horas_tenant_id_projeto_id_data",
                schema: "timesheet",
                table: "lancamento_horas",
                columns: new[] { "tenant_id", "projeto_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_projeto_cliente_id_nome",
                schema: "timesheet",
                table: "projeto",
                columns: new[] { "cliente_id", "nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_projeto_tenant_id",
                schema: "timesheet",
                table: "projeto",
                column: "tenant_id");
            migrationBuilder.Sql(SqlSeguranca.TimesheetUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SqlSeguranca.TimesheetDown);

            migrationBuilder.DropTable(
                name: "lancamento_horas",
                schema: "timesheet");

            migrationBuilder.DropTable(
                name: "projeto",
                schema: "timesheet");

            migrationBuilder.DropTable(
                name: "cliente",
                schema: "timesheet");
        }
    }
}
