using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gimtask.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendanceStatusAndPicture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AttendanceStatus",
                table: "AttendanceRawLogs",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PictureUrl",
                table: "AttendanceRawLogs",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AttendanceStatus",
                table: "AttendanceRawLogs");

            migrationBuilder.DropColumn(
                name: "PictureUrl",
                table: "AttendanceRawLogs");
        }
    }
}
