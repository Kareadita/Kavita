using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kavita.Database.Migrations
{
    /// <inheritdoc />
    public partial class KoboDeviceProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "KoboDeviceProfile",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Preset = table.Column<int>(type: "INTEGER", nullable: false),
                    ReadingDirectionOverride = table.Column<int>(type: "INTEGER", nullable: true),
                    Width = table.Column<int>(type: "INTEGER", nullable: false),
                    Height = table.Column<int>(type: "INTEGER", nullable: false),
                    IsGreyscale = table.Column<bool>(type: "INTEGER", nullable: false),
                    KoboModelId = table.Column<string>(type: "TEXT", nullable: false),
                    KoboDeviceId = table.Column<string>(type: "TEXT", nullable: false),
                    AppUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    ImageSteps_AllowUpscale = table.Column<bool>(type: "INTEGER", nullable: false),
                    ImageSteps_AutoContrast = table.Column<bool>(type: "INTEGER", nullable: false),
                    ImageSteps_BlackLevel = table.Column<bool>(type: "INTEGER", nullable: false),
                    ImageSteps_CropMargins = table.Column<int>(type: "INTEGER", nullable: false),
                    ImageSteps_EraseRainbow = table.Column<bool>(type: "INTEGER", nullable: false),
                    ImageSteps_Gamma = table.Column<float>(type: "REAL", nullable: true),
                    ImageSteps_Quantize = table.Column<bool>(type: "INTEGER", nullable: false),
                    ImageSteps_Spreads = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KoboDeviceProfile", x => x.Id);
                    table.ForeignKey(
                        name: "FK_KoboDeviceProfile_AspNetUsers_AppUserId",
                        column: x => x.AppUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KoboDeviceProfile_AppUserId_KoboDeviceId",
                table: "KoboDeviceProfile",
                columns: new[] { "AppUserId", "KoboDeviceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KoboDeviceProfile");
        }
    }
}
