using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPartialAttendanceDeductionFactors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PartialAttendanceWithPermissionDeductionFactor",
                table: "PayrollPolicies",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PartialAttendanceWithoutPermissionDeductionFactor",
                table: "PayrollPolicies",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PartialAttendanceWithPermissionDeductionFactor",
                table: "PayrollPolicies");

            migrationBuilder.DropColumn(
                name: "PartialAttendanceWithoutPermissionDeductionFactor",
                table: "PayrollPolicies");
        }
    }
}
