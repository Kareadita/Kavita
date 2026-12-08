using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kavita.Database.Migrations
{
    /// <inheritdoc />
    public partial class LibraryScanOutcome : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ScanInfo",
                table: "Library",
                type: "TEXT",
                nullable: false,
                defaultValue: "{\"Normal\":null,\"Forced\":null,\"LastOutcome\":null,\"LastOutcomeAtUtc\":null}",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldDefaultValue: "{\"Normal\":null,\"Forced\":null}");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ScanInfo",
                table: "Library",
                type: "TEXT",
                nullable: false,
                defaultValue: "{\"Normal\":null,\"Forced\":null}",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldDefaultValue: "{\"Normal\":null,\"Forced\":null,\"LastOutcome\":null,\"LastOutcomeAtUtc\":null}");
        }
    }
}
