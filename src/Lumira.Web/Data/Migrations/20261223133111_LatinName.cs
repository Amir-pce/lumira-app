using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lumira.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class LatinName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LatinName",
                table: "Salons",
                type: "varchar(24)",
                unicode: false,
                maxLength: 24,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LatinName",
                table: "Salons");
        }
    }
}
