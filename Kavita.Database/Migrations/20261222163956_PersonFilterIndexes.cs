using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kavita.Database.Migrations
{
    /// <inheritdoc />
    public partial class PersonFilterIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SeriesMetadataPeople_PersonId",
                table: "SeriesMetadataPeople");

            migrationBuilder.DropIndex(
                name: "IX_ChapterPeople_PersonId",
                table: "ChapterPeople");

            migrationBuilder.CreateIndex(
                name: "IX_SeriesMetadataPeople_PersonId_Role_SeriesMetadataId",
                table: "SeriesMetadataPeople",
                columns: new[] { "PersonId", "Role", "SeriesMetadataId" });

            migrationBuilder.CreateIndex(
                name: "IX_Person_NormalizedName",
                table: "Person",
                column: "NormalizedName");

            migrationBuilder.CreateIndex(
                name: "IX_ChapterPeople_PersonId_Role_ChapterId",
                table: "ChapterPeople",
                columns: new[] { "PersonId", "Role", "ChapterId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SeriesMetadataPeople_PersonId_Role_SeriesMetadataId",
                table: "SeriesMetadataPeople");

            migrationBuilder.DropIndex(
                name: "IX_Person_NormalizedName",
                table: "Person");

            migrationBuilder.DropIndex(
                name: "IX_ChapterPeople_PersonId_Role_ChapterId",
                table: "ChapterPeople");

            migrationBuilder.CreateIndex(
                name: "IX_SeriesMetadataPeople_PersonId",
                table: "SeriesMetadataPeople",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_ChapterPeople_PersonId",
                table: "ChapterPeople",
                column: "PersonId");
        }
    }
}
