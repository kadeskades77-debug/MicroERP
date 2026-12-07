using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEarlyRepaymentD4a : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "EarlyPaidAmount",
                table: "EmployeeLoans",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "CollectedAmount",
                table: "EmployeeLoanInstallments",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // G6 D4a approved backfill: rows already collected through
            // payroll (Status = 3 / Paid) collected exactly their Amount.
            // EarlyPaidAmount needs no backfill: no early repayment exists
            // historically, so DEFAULT 0 is already correct.
            migrationBuilder.Sql(
                "UPDATE [EmployeeLoanInstallments] SET [CollectedAmount] = [Amount] WHERE [Status] = 3;");

            migrationBuilder.CreateTable(
                name: "EmployeeLoanEarlyRepayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeLoanId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedByUserId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeLoanEarlyRepayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeLoanEarlyRepayments_AspNetUsers_ApprovedByUserId",
                        column: x => x.ApprovedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeLoanEarlyRepayments_EmployeeLoans_EmployeeLoanId",
                        column: x => x.EmployeeLoanId,
                        principalTable: "EmployeeLoans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLoanEarlyRepayments_ApprovedByUserId",
                table: "EmployeeLoanEarlyRepayments",
                column: "ApprovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLoanEarlyRepayments_EmployeeLoanId_Status",
                table: "EmployeeLoanEarlyRepayments",
                columns: new[] { "EmployeeLoanId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeLoanEarlyRepayments");

            migrationBuilder.DropColumn(
                name: "EarlyPaidAmount",
                table: "EmployeeLoans");

            migrationBuilder.DropColumn(
                name: "CollectedAmount",
                table: "EmployeeLoanInstallments");
        }
    }
}
