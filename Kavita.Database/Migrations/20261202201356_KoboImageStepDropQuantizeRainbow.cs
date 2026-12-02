using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kavita.Database.Migrations
{
    /// <inheritdoc />
    public partial class KoboImageStepDropQuantizeRainbow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImageSteps_EraseRainbow",
                table: "KoboDeviceProfile");

            migrationBuilder.DropColumn(
                name: "ImageSteps_Quantize",
                table: "KoboDeviceProfile");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ImageSteps_EraseRainbow",
                table: "KoboDeviceProfile",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ImageSteps_Quantize",
                table: "KoboDeviceProfile",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }
    }
}
