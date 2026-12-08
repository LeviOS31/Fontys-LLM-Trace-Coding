using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Judge.Migrations
{
    /// <inheritdoc />
    public partial class GroupTestingRunsByTemplate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "JudgeTemplateId",
                table: "JudgeCollections",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_JudgeCollections_ProjectVersionId_JudgeTemplateId",
                table: "JudgeCollections",
                columns: new[] { "ProjectVersionId", "JudgeTemplateId" },
                unique: true,
                filter: "\"IsEvaluation\" = false AND \"JudgeTemplateId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JudgeCollections_ProjectVersionId_JudgeTemplateId",
                table: "JudgeCollections");

            migrationBuilder.DropColumn(
                name: "JudgeTemplateId",
                table: "JudgeCollections");
        }
    }
}
