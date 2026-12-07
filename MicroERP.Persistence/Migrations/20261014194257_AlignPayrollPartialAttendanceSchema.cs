using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AlignPayrollPartialAttendanceSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PartialAttendancePercentage",
                table: "PayrollPolicies");

            migrationBuilder.DropColumn(
                name: "PartialAttendanceDeductionFactor",
                table: "PayrollPolicies");

            migrationBuilder.AlterColumn<decimal>(
                name: "PartialAttendanceWithPermissionPercentage",
                table: "PayrollPolicies",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)");

            migrationBuilder.AlterColumn<decimal>(
                name: "PartialAttendanceWithoutPermissionPercentage",
                table: "PayrollPolicies",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Reversibility limitation: the dropped legacy columns are
            // recreated EMPTY below; their deleted rows/values are NOT restored.
            migrationBuilder.AlterColumn<decimal>(
                name: "PartialAttendanceWithPermissionPercentage",
                table: "PayrollPolicies",
                type: "decimal(18,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(5,2)",
                oldPrecision: 5,
                oldScale: 2);

            migrationBuilder.AlterColumn<decimal>(
                name: "PartialAttendanceWithoutPermissionPercentage",
                table: "PayrollPolicies",
                type: "decimal(18,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(5,2)",
                oldPrecision: 5,
                oldScale: 2);

            migrationBuilder.AddColumn<decimal>(
                name: "PartialAttendancePercentage",
                table: "PayrollPolicies",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PartialAttendanceDeductionFactor",
                table: "PayrollPolicies",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }
    }
}
