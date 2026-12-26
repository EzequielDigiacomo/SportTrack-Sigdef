using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportTrack_Sigdef.AccesoDatos.Migrations
{
    /// <inheritdoc />
    public partial class AddComprobanteToAvisosYPagos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AvisoPagoId",
                schema: "regatas",
                table: "Pagos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ComprobanteNombre",
                schema: "regatas",
                table: "Pagos",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ComprobanteUrl",
                schema: "regatas",
                table: "Pagos",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ComprobanteContentType",
                schema: "federacion",
                table: "AvisosPago",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ComprobanteNombre",
                schema: "federacion",
                table: "AvisosPago",
                type: "character varying(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ComprobantePublicId",
                schema: "federacion",
                table: "AvisosPago",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ComprobanteUrl",
                schema: "federacion",
                table: "AvisosPago",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AvisoPagoId",
                schema: "regatas",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "ComprobanteNombre",
                schema: "regatas",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "ComprobanteUrl",
                schema: "regatas",
                table: "Pagos");

            migrationBuilder.DropColumn(
                name: "ComprobanteContentType",
                schema: "federacion",
                table: "AvisosPago");

            migrationBuilder.DropColumn(
                name: "ComprobanteNombre",
                schema: "federacion",
                table: "AvisosPago");

            migrationBuilder.DropColumn(
                name: "ComprobantePublicId",
                schema: "federacion",
                table: "AvisosPago");

            migrationBuilder.DropColumn(
                name: "ComprobanteUrl",
                schema: "federacion",
                table: "AvisosPago");
        }
    }
}
