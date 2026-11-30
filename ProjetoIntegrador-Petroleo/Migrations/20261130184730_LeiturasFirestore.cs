using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjetoIntegrador_Petroleo.Migrations
{
    /// <inheritdoc />
    public partial class LeiturasFirestore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "LimitesAtivos",
                table: "Parametros",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "OrigemChave",
                table: "Leituras",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrigemDispositivo",
                table: "Leituras",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Leituras_OrigemChave",
                table: "Leituras",
                column: "OrigemChave",
                unique: true,
                filter: "[OrigemChave] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Leituras_OrigemDispositivo_DataHora",
                table: "Leituras",
                columns: new[] { "OrigemDispositivo", "DataHora" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Leituras_OrigemChave",
                table: "Leituras");

            migrationBuilder.DropIndex(
                name: "IX_Leituras_OrigemDispositivo_DataHora",
                table: "Leituras");

            migrationBuilder.DropColumn(
                name: "LimitesAtivos",
                table: "Parametros");

            migrationBuilder.DropColumn(
                name: "OrigemChave",
                table: "Leituras");

            migrationBuilder.DropColumn(
                name: "OrigemDispositivo",
                table: "Leituras");
        }
    }
}
