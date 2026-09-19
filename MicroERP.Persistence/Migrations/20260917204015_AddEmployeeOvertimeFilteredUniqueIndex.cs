using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeOvertimeFilteredUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_EmployeeOvertimes_EmployeeId_StartDateTime_EndDateTime_Source",
                table: "EmployeeOvertimes",
                columns: new[] { "EmployeeId", "StartDateTime", "EndDateTime", "Source" },
                unique: true,
                filter: "[Status] IN (1, 2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EmployeeOvertimes_EmployeeId_StartDateTime_EndDateTime_Source",
                table: "EmployeeOvertimes");
        }
    }
}
