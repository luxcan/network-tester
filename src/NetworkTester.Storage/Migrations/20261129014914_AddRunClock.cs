using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NetworkTester.Storage.Migrations
{
    /// <inheritdoc />
    public partial class AddRunClock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClockJson",
                table: "Runs",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClockJson",
                table: "Runs");
        }
    }
}
