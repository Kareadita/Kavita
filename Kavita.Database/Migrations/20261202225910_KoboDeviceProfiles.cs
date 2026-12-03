using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kavita.Database.Migrations
{
    /// <inheritdoc />
    public partial class KoboDeviceProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "RemovedChapterIds",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldNullable: true,
                oldDefaultValue: "[]");

            migrationBuilder.AlterColumn<string>(
                name: "ReadingListsIds",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "KoboDeviceId",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "CollectionsIds",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ChapterIds",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClientDeviceId",
                table: "KoboSyncPoints",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "KoboDeviceProfile",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Preset = table.Column<int>(type: "INTEGER", nullable: false),
                    ReadingDirectionOverride = table.Column<int>(type: "INTEGER", nullable: true),
                    Width = table.Column<int>(type: "INTEGER", nullable: false),
                    Height = table.Column<int>(type: "INTEGER", nullable: false),
                    IsGreyscale = table.Column<bool>(type: "INTEGER", nullable: false),
                    KoboModelId = table.Column<string>(type: "TEXT", nullable: false),
                    KoboDeviceId = table.Column<string>(type: "TEXT", nullable: false),
                    AppUserId = table.Column<int>(type: "INTEGER", nullable: false),
                    ImageSteps_AllowUpscale = table.Column<bool>(type: "INTEGER", nullable: false),
                    ImageSteps_AutoContrast = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    ImageSteps_BlackLevel = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    ImageSteps_CropMargins = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 2),
                    ImageSteps_Gamma = table.Column<float>(type: "REAL", nullable: true),
                    ImageSteps_Quality = table.Column<int>(type: "INTEGER", nullable: false),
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
                name: "IX_KoboSyncPoints_ClientDeviceId",
                table: "KoboSyncPoints",
                column: "ClientDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_KoboDeviceProfile_AppUserId_KoboDeviceId",
                table: "KoboDeviceProfile",
                columns: new[] { "AppUserId", "KoboDeviceId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_KoboSyncPoints_ClientDevice_ClientDeviceId",
                table: "KoboSyncPoints",
                column: "ClientDeviceId",
                principalTable: "ClientDevice",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_KoboSyncPoints_ClientDevice_ClientDeviceId",
                table: "KoboSyncPoints");

            migrationBuilder.DropTable(
                name: "KoboDeviceProfile");

            migrationBuilder.DropIndex(
                name: "IX_KoboSyncPoints_ClientDeviceId",
                table: "KoboSyncPoints");

            migrationBuilder.DropColumn(
                name: "ClientDeviceId",
                table: "KoboSyncPoints");

            migrationBuilder.AlterColumn<string>(
                name: "RemovedChapterIds",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: true,
                defaultValue: "[]",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldDefaultValue: "[]");

            migrationBuilder.AlterColumn<string>(
                name: "ReadingListsIds",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT");

            migrationBuilder.AlterColumn<string>(
                name: "KoboDeviceId",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT");

            migrationBuilder.AlterColumn<string>(
                name: "CollectionsIds",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT");

            migrationBuilder.AlterColumn<string>(
                name: "ChapterIds",
                table: "KoboSyncPoints",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT");
        }
    }
}
