using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPayrollAdjustmentSourceOvertimeId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceOvertimeId",
                table: "PayrollAdjustments",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayrollAdjustments_SourceOvertimeId",
                table: "PayrollAdjustments",
                column: "SourceOvertimeId",
                unique: true,
                filter: "[SourceOvertimeId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_PayrollAdjustments_EmployeeOvertimes_SourceOvertimeId",
                table: "PayrollAdjustments",
                column: "SourceOvertimeId",
                principalTable: "EmployeeOvertimes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PayrollAdjustments_EmployeeOvertimes_SourceOvertimeId",
                table: "PayrollAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_PayrollAdjustments_SourceOvertimeId",
                table: "PayrollAdjustments");

            migrationBuilder.DropColumn(
                name: "SourceOvertimeId",
                table: "PayrollAdjustments");
        }
    }
}
