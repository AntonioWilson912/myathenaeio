using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyAthenaeio.Migrations
{
    /// <inheritdoc />
    public partial class CleanAuthorOLKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Authors SET OpenLibraryKey = NULL WHERE TRIM(OpenLibraryKey) = ''");

            migrationBuilder.DropIndex(
                name: "IX_Authors_OpenLibraryKey",
                table: "Authors");

            migrationBuilder.CreateIndex(
                name: "IX_Authors_OpenLibraryKey",
                table: "Authors",
                column: "OpenLibraryKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Authors_OpenLibraryKey",
                table: "Authors");

            migrationBuilder.CreateIndex(
                name: "IX_Authors_OpenLibraryKey",
                table: "Authors",
                column: "OpenLibraryKey",
                unique: true,
                filter: "OpenLibraryKey IS NOT NULL");
        }
    }
}
