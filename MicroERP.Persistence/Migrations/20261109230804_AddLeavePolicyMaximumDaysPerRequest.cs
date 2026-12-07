using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeavePolicyMaximumDaysPerRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaximumDaysPerRequest",
                table: "LeavePolicies",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -9,
                column: "MaximumDaysPerRequest",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -8,
                column: "MaximumDaysPerRequest",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -7,
                column: "MaximumDaysPerRequest",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -6,
                column: "MaximumDaysPerRequest",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -5,
                column: "MaximumDaysPerRequest",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -4,
                column: "MaximumDaysPerRequest",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -3,
                column: "MaximumDaysPerRequest",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -2,
                column: "MaximumDaysPerRequest",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: -1,
                column: "MaximumDaysPerRequest",
                value: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaximumDaysPerRequest",
                table: "LeavePolicies");
        }
    }
}
