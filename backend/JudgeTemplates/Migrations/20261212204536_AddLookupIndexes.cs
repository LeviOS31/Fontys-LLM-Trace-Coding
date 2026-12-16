using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JudgeTemplates.Migrations
{
    /// <inheritdoc />
    public partial class AddLookupIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_JudgeTemplates_ProjectVersionId",
                table: "JudgeTemplates",
                column: "ProjectVersionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JudgeTemplates_ProjectVersionId",
                table: "JudgeTemplates");
        }
    }
}
