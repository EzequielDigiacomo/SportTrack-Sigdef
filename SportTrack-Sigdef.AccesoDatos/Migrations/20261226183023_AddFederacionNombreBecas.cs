using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportTrack_Sigdef.AccesoDatos.Migrations
{
    /// <inheritdoc />
    public partial class AddFederacionNombreBecas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NombreBeca1",
                schema: "federacion",
                table: "Federaciones",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "ENARD");

            migrationBuilder.AddColumn<string>(
                name: "NombreBeca2",
                schema: "federacion",
                table: "Federaciones",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "SDN");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NombreBeca1",
                schema: "federacion",
                table: "Federaciones");

            migrationBuilder.DropColumn(
                name: "NombreBeca2",
                schema: "federacion",
                table: "Federaciones");
        }
    }
}
