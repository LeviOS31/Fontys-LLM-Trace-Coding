using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Settings.Migrations
{
    /// <summary>
    /// Switches the seeded LLM settings from the Ollama Cloud model to the self-hosted default model.
    /// Only a row that still holds the old cloud default is changed, so a model or provider someone
    /// picked in the LLM settings is kept.
    /// </summary>
    public partial class SelfHostedOllamaDefaultModel : Migration
    {
        private const string SeededUserId = "ec1145a3-869d-4b06-b4ae-7308d85839b7";
        private const string CloudModel = "gpt-oss:120b-cloud";
        private const string SelfHostedModel = "qwen3.5:35b-a3b";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                UPDATE "ChatClientConfigurations"
                SET "Model" = '{SelfHostedModel}'
                WHERE "UserId" = '{SeededUserId}' AND "Model" = '{CloudModel}';
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                UPDATE "ChatClientConfigurations"
                SET "Model" = '{CloudModel}'
                WHERE "UserId" = '{SeededUserId}' AND "Model" = '{SelfHostedModel}';
                """
            );
        }
    }
}
