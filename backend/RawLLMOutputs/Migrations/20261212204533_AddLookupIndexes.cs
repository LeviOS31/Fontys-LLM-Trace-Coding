using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RawLLMOutputs.Migrations
{
    /// <inheritdoc />
    public partial class AddLookupIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_RawLLMOutputs_VersionId",
                table: "RawLLMOutputs",
                column: "VersionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RawLLMOutputs_VersionId",
                table: "RawLLMOutputs");
        }
    }
}
