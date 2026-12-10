using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChatbotAppDotNet.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTokenUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "InputTokens",
                table: "Messages",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OutputTokens",
                table: "Messages",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TotalTokens",
                table: "Messages",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InputTokens",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "OutputTokens",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "TotalTokens",
                table: "Messages");
        }
    }
}
