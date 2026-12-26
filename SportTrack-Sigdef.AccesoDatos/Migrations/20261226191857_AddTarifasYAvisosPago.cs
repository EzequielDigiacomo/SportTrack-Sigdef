using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SportTrack_Sigdef.AccesoDatos.Migrations
{
    /// <inheritdoc />
    public partial class AddTarifasYAvisosPago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "TarifaAtleta",
                schema: "federacion",
                table: "Federaciones",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TarifaClub",
                schema: "federacion",
                table: "Federaciones",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "AvisosPago",
                schema: "federacion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IdFederacion = table.Column<int>(type: "integer", nullable: false),
                    IdClub = table.Column<int>(type: "integer", nullable: false),
                    EnviadoPorUsuarioId = table.Column<int>(type: "integer", nullable: true),
                    EnviadoPor = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    IncluyeAfiliacionClub = table.Column<bool>(type: "boolean", nullable: false),
                    AtletasIdsJson = table.Column<string>(type: "text", nullable: false, defaultValue: "[]"),
                    MontoInformado = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    MedioPago = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Referencia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Notas = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    FechaEnvio = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaRevision = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevisadoPor = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    MotivoRechazo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AvisosPago", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AvisosPago_Clubes_IdClub",
                        column: x => x.IdClub,
                        principalSchema: "catalogos",
                        principalTable: "Clubes",
                        principalColumn: "IdClub",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AvisosPago_Federaciones_IdFederacion",
                        column: x => x.IdFederacion,
                        principalSchema: "federacion",
                        principalTable: "Federaciones",
                        principalColumn: "IdFederacion",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AvisosPago_IdClub_FechaEnvio",
                schema: "federacion",
                table: "AvisosPago",
                columns: new[] { "IdClub", "FechaEnvio" });

            migrationBuilder.CreateIndex(
                name: "IX_AvisosPago_IdFederacion_Estado_FechaEnvio",
                schema: "federacion",
                table: "AvisosPago",
                columns: new[] { "IdFederacion", "Estado", "FechaEnvio" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AvisosPago",
                schema: "federacion");

            migrationBuilder.DropColumn(
                name: "TarifaAtleta",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "TarifaClub",
                schema: "federacion",
                table: "Federaciones");
        }
    }
}
