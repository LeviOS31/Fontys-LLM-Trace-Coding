using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Judge.Migrations
{
    /// <inheritdoc />
    public partial class updatedJudgedTracesTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "JudgeRunId",
                table: "JudgeTraceFeedbacks",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_JudgeTraceFeedbacks_JudgeRunId",
                table: "JudgeTraceFeedbacks",
                column: "JudgeRunId");

            migrationBuilder.AddForeignKey(
                name: "FK_JudgeTraceFeedbacks_JudgeRuns_JudgeRunId",
                table: "JudgeTraceFeedbacks",
                column: "JudgeRunId",
                principalTable: "JudgeRuns",
                principalColumn: "JudgeRunId",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JudgeTraceFeedbacks_JudgeRuns_JudgeRunId",
                table: "JudgeTraceFeedbacks");

            migrationBuilder.DropIndex(
                name: "IX_JudgeTraceFeedbacks_JudgeRunId",
                table: "JudgeTraceFeedbacks");

            migrationBuilder.DropColumn(
                name: "JudgeRunId",
                table: "JudgeTraceFeedbacks");
        }
    }
}
