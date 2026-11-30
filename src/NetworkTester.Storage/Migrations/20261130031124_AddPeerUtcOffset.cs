using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NetworkTester.Storage.Migrations
{
    /// <inheritdoc />
    public partial class AddPeerUtcOffset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "UtcOffsetMinutes",
                table: "Devices",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UtcOffsetMinutes",
                table: "Devices");
        }
    }
}
