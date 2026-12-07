using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeBankAccountInvariants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE [EmployeeBankAccounts]
                SET [IsPrimary] = 0
                WHERE [IsPrimary] = 1
                  AND ([IsActive] = 0 OR [IsDeleted] = 1);

                UPDATE [EmployeeBankAccounts]
                SET [IsPrimary] = 0
                WHERE [IsPrimary] = 1
                  AND [IsActive] = 1
                  AND [IsDeleted] = 0
                  AND EXISTS (
                      SELECT 1
                      FROM [EmployeeBankAccounts] [Other]
                      WHERE [Other].[EmployeeId] = [EmployeeBankAccounts].[EmployeeId]
                        AND [Other].[IsPrimary] = 1
                        AND [Other].[IsActive] = 1
                        AND [Other].[IsDeleted] = 0
                        AND [Other].[Id] < [EmployeeBankAccounts].[Id]);
            ");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeBankAccounts_Primary",
                table: "EmployeeBankAccounts");

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 5,
                column: "MaximumDaysPerYear",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 6,
                column: "MaximumDaysPerYear",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 7,
                column: "MaximumDaysPerYear",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 8,
                column: "MaximumDaysPerYear",
                value: 0);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 9,
                column: "MaximumDaysPerYear",
                value: 0);

            migrationBuilder.CreateIndex(
                name: "UX_EmployeeBankAccounts_ActivePrimary",
                table: "EmployeeBankAccounts",
                column: "EmployeeId",
                unique: true,
                filter: "[IsPrimary] = 1 AND [IsActive] = 1 AND [IsDeleted] = 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmployeeBankAccounts_PrimaryRequiresActive",
                table: "EmployeeBankAccounts",
                sql: "[IsPrimary] = 0 OR ([IsActive] = 1 AND [IsDeleted] = 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_EmployeeBankAccounts_ActivePrimary",
                table: "EmployeeBankAccounts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmployeeBankAccounts_PrimaryRequiresActive",
                table: "EmployeeBankAccounts");

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 5,
                column: "MaximumDaysPerYear",
                value: 60);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 6,
                column: "MaximumDaysPerYear",
                value: 5);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 7,
                column: "MaximumDaysPerYear",
                value: 7);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 8,
                column: "MaximumDaysPerYear",
                value: 3);

            migrationBuilder.UpdateData(
                table: "LeavePolicies",
                keyColumn: "Id",
                keyValue: 9,
                column: "MaximumDaysPerYear",
                value: 30);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeBankAccounts_Primary",
                table: "EmployeeBankAccounts",
                columns: new[] { "EmployeeId", "IsPrimary" });
        }
    }
}
