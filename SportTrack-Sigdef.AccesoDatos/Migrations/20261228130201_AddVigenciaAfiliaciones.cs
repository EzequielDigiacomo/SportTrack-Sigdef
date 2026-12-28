using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportTrack_Sigdef.AccesoDatos.Migrations
{
    /// <inheritdoc />
    public partial class AddVigenciaAfiliaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE federacion.""DocumentacionPersonas""
                SET ""FechaVencimiento"" =
                    ((((""FechaCarga"" AT TIME ZONE 'UTC') - interval '3 hours')::date + interval '1 year') AT TIME ZONE 'UTC')
                WHERE ""TipoDocumento"" = 3;

                UPDATE federacion.""AtletasFederados"" a
                SET ""PresentoAptoMedico"" = TRUE,
                    ""FechaAptoMedico"" = d.""FechaCarga"",
                    ""FechaVencimientoApto"" = d.""FechaVencimiento""
                FROM (
                    SELECT DISTINCT ON (""PersonaId"") ""PersonaId"", ""FechaCarga"", ""FechaVencimiento""
                    FROM federacion.""DocumentacionPersonas""
                    WHERE ""TipoDocumento"" = 3 AND ""PersonaId"" IS NOT NULL
                    ORDER BY ""PersonaId"", ""FechaCarga"" DESC, ""Id"" DESC
                ) d
                WHERE a.""ParticipanteId"" = d.""PersonaId"";
            ");
            migrationBuilder.AddColumn<int>(
                name: "VigenciaAtletaCantidad",
                schema: "federacion",
                table: "Federaciones",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<int>(
                name: "VigenciaAtletaDia",
                schema: "federacion",
                table: "Federaciones",
                type: "integer",
                nullable: false,
                defaultValue: 31);

            migrationBuilder.AddColumn<int>(
                name: "VigenciaAtletaMes",
                schema: "federacion",
                table: "Federaciones",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<int>(
                name: "VigenciaAtletaModo",
                schema: "federacion",
                table: "Federaciones",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "VigenciaAtletaUnidad",
                schema: "federacion",
                table: "Federaciones",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "meses");

            migrationBuilder.AddColumn<int>(
                name: "VigenciaClubCantidad",
                schema: "federacion",
                table: "Federaciones",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<int>(
                name: "VigenciaClubDia",
                schema: "federacion",
                table: "Federaciones",
                type: "integer",
                nullable: false,
                defaultValue: 31);

            migrationBuilder.AddColumn<int>(
                name: "VigenciaClubMes",
                schema: "federacion",
                table: "Federaciones",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<int>(
                name: "VigenciaClubModo",
                schema: "federacion",
                table: "Federaciones",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "VigenciaClubUnidad",
                schema: "federacion",
                table: "Federaciones",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "meses");

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaInicioAfiliacion",
                schema: "catalogos",
                table: "Clubes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaVencimientoAfiliacion",
                schema: "catalogos",
                table: "Clubes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaInicioAfiliacion",
                schema: "federacion",
                table: "AtletasFederados",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaVencimientoAfiliacion",
                schema: "federacion",
                table: "AtletasFederados",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VigenciaAtletaCantidad",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaAtletaDia",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaAtletaMes",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaAtletaModo",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaAtletaUnidad",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaClubCantidad",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaClubDia",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaClubMes",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaClubModo",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "VigenciaClubUnidad",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "FechaInicioAfiliacion",
                schema: "catalogos",
                table: "Clubes");

            migrationBuilder.DropColumn(
                name: "FechaVencimientoAfiliacion",
                schema: "catalogos",
                table: "Clubes");

            migrationBuilder.DropColumn(
                name: "FechaInicioAfiliacion",
                schema: "federacion",
                table: "AtletasFederados");

            migrationBuilder.DropColumn(
                name: "FechaVencimientoAfiliacion",
                schema: "federacion",
                table: "AtletasFederados");
        }
    }
}
