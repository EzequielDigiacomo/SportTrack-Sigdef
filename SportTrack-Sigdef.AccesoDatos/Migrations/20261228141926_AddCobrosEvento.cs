using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SportTrack_Sigdef.AccesoDatos.Migrations
{
    /// <inheritdoc />
    public partial class AddCobrosEvento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CobroEventoId",
                schema: "regatas",
                table: "Pagos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaLimitePago",
                schema: "regatas",
                table: "Eventos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CobrosEvento",
                schema: "regatas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventoId = table.Column<int>(type: "integer", nullable: false),
                    ParticipanteId = table.Column<int>(type: "integer", nullable: false),
                    Monto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Pagado = table.Column<bool>(type: "boolean", nullable: false),
                    MontoPagado = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    FechaGeneracion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaPago = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CobrosEvento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CobrosEvento_Eventos_EventoId",
                        column: x => x.EventoId,
                        principalSchema: "regatas",
                        principalTable: "Eventos",
                        principalColumn: "IdEvento",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CobrosEvento_Participantes_ParticipanteId",
                        column: x => x.ParticipanteId,
                        principalSchema: "regatas",
                        principalTable: "Participantes",
                        principalColumn: "ParticipanteId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pagos_CobroEventoId",
                schema: "regatas",
                table: "Pagos",
                column: "CobroEventoId");

            migrationBuilder.CreateIndex(
                name: "IX_CobrosEvento_EventoId_ParticipanteId",
                schema: "regatas",
                table: "CobrosEvento",
                columns: new[] { "EventoId", "ParticipanteId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CobrosEvento_ParticipanteId",
                schema: "regatas",
                table: "CobrosEvento",
                column: "ParticipanteId");

            migrationBuilder.AddForeignKey(
                name: "FK_Pagos_CobrosEvento_CobroEventoId",
                schema: "regatas",
                table: "Pagos",
                column: "CobroEventoId",
                principalSchema: "regatas",
                principalTable: "CobrosEvento",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.Sql(@"
                INSERT INTO regatas.""CobrosEvento""
                    (""EventoId"", ""ParticipanteId"", ""Monto"", ""Pagado"", ""MontoPagado"", ""FechaGeneracion"", ""FechaPago"", ""Activo"")
                SELECT g.""IdEvento"", g.""ParticipanteId"", e.""PrecioBase"", g.""Pagado"",
                       CASE WHEN g.""Pagado"" THEN COALESCE(pg.""Monto"", e.""PrecioBase"") ELSE NULL END,
                       g.""Fecha"",
                       CASE WHEN g.""Pagado"" THEN pg.""FechaPago"" ELSE NULL END,
                       TRUE
                FROM (
                    SELECT x.""IdEvento"", x.""ParticipanteId"", BOOL_OR(x.""Pagado"") AS ""Pagado"", MIN(x.""FechaInscripcion"") AS ""Fecha""
                    FROM (
                        SELECT ep.""IdEvento"", i.""IdParticipante"" AS ""ParticipanteId"", i.""Pagado"", i.""FechaInscripcion""
                        FROM regatas.""Inscripciones"" i
                        JOIN regatas.""EventoPruebas"" ep ON ep.""IdEventoPrueba"" = i.""IdEventoPrueba""
                        WHERE i.""IdParticipante"" IS NOT NULL AND i.""Estado"" <> 'Retirado'
                        UNION ALL
                        SELECT ep.""IdEvento"", t.""ParticipanteId"", i.""Pagado"", i.""FechaInscripcion""
                        FROM regatas.""InscripcionTripulantes"" t
                        JOIN regatas.""Inscripciones"" i ON i.""IdInscripcion"" = t.""InscripcionId""
                        JOIN regatas.""EventoPruebas"" ep ON ep.""IdEventoPrueba"" = i.""IdEventoPrueba""
                        WHERE i.""Estado"" <> 'Retirado'
                    ) x
                    GROUP BY x.""IdEvento"", x.""ParticipanteId""
                ) g
                JOIN regatas.""Eventos"" e ON e.""IdEvento"" = g.""IdEvento""
                LEFT JOIN LATERAL (
                    SELECT SUM(p.""Monto"") AS ""Monto"", MAX(p.""FechaPago"") AS ""FechaPago""
                    FROM regatas.""Pagos"" p
                    JOIN regatas.""Inscripciones"" i ON i.""IdInscripcion"" = p.""InscripcionId""
                    JOIN regatas.""EventoPruebas"" ep ON ep.""IdEventoPrueba"" = i.""IdEventoPrueba""
                    WHERE p.""TipoPago"" = 'InscripcionEvento'
                      AND p.""ParticipanteId"" = g.""ParticipanteId""
                      AND ep.""IdEvento"" = g.""IdEvento""
                ) pg ON TRUE;

                UPDATE regatas.""Pagos"" p
                SET ""CobroEventoId"" = c.""Id""
                FROM regatas.""Inscripciones"" i
                JOIN regatas.""EventoPruebas"" ep ON ep.""IdEventoPrueba"" = i.""IdEventoPrueba""
                JOIN regatas.""CobrosEvento"" c ON c.""EventoId"" = ep.""IdEvento""
                WHERE p.""TipoPago"" = 'InscripcionEvento'
                  AND p.""InscripcionId"" = i.""IdInscripcion""
                  AND c.""ParticipanteId"" = p.""ParticipanteId"";

                UPDATE regatas.""Inscripciones"" i
                SET ""Pagado"" = c.""Pagado""
                FROM regatas.""EventoPruebas"" ep, regatas.""CobrosEvento"" c
                WHERE ep.""IdEventoPrueba"" = i.""IdEventoPrueba""
                  AND c.""EventoId"" = ep.""IdEvento""
                  AND c.""ParticipanteId"" = i.""IdParticipante""
                  AND i.""Pagado"" <> c.""Pagado"";
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Pagos_CobrosEvento_CobroEventoId",
                schema: "regatas",
                table: "Pagos");

            migrationBuilder.DropTable(
                name: "CobrosEvento",
                schema: "regatas");

            migrationBuilder.DropIndex(
                name: "IX_Pagos_CobroEventoId",
                schema: "regatas",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "CobroEventoId",
                schema: "regatas",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "FechaLimitePago",
                schema: "regatas",
                table: "Eventos");
        }
    }
}
