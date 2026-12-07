using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeLeaveCarryForward : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmployeeLeaveCarryForwards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    LeaveType = table.Column<int>(type: "int", nullable: false),
                    SourceYear = table.Column<int>(type: "int", nullable: false),
                    EligibleDays = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ApprovedDays = table.Column<int>(type: "int", nullable: true),
                    ApprovedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RejectedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RejectedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RejectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpiredOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiredDays = table.Column<int>(type: "int", nullable: false),
                    ConsumedDays = table.Column<int>(type: "int", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeLeaveCarryForwards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeLeaveCarryForwards_AspNetUsers_ApprovedByUserId",
                        column: x => x.ApprovedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeLeaveCarryForwards_AspNetUsers_RejectedByUserId",
                        column: x => x.RejectedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeLeaveCarryForwards_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeLeaveConsumptionAllocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeLeaveId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    LeaveConsumptionSource = table.Column<int>(type: "int", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    CarryForwardId = table.Column<int>(type: "int", nullable: true),
                    Days = table.Column<int>(type: "int", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeLeaveConsumptionAllocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeLeaveConsumptionAllocations_EmployeeLeaveCarryForwards_CarryForwardId",
                        column: x => x.CarryForwardId,
                        principalTable: "EmployeeLeaveCarryForwards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeLeaveConsumptionAllocations_EmployeeLeaves_EmployeeLeaveId",
                        column: x => x.EmployeeLeaveId,
                        principalTable: "EmployeeLeaves",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeLeaveConsumptionAllocations_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveCarryForwards_ApprovedByUserId",
                table: "EmployeeLeaveCarryForwards",
                column: "ApprovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveCarryForwards_EmployeeId",
                table: "EmployeeLeaveCarryForwards",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveCarryForwards_EmployeeId_SourceYear_LeaveType",
                table: "EmployeeLeaveCarryForwards",
                columns: new[] { "EmployeeId", "SourceYear", "LeaveType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveCarryForwards_RejectedByUserId",
                table: "EmployeeLeaveCarryForwards",
                column: "RejectedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveCarryForwards_Status",
                table: "EmployeeLeaveCarryForwards",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveConsumptionAllocations_CarryForwardId",
                table: "EmployeeLeaveConsumptionAllocations",
                column: "CarryForwardId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveConsumptionAllocations_EmployeeId",
                table: "EmployeeLeaveConsumptionAllocations",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveConsumptionAllocations_EmployeeLeaveId",
                table: "EmployeeLeaveConsumptionAllocations",
                column: "EmployeeLeaveId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeLeaveConsumptionAllocations_EmployeeLeaveId_LeaveConsumptionSource_Year_CarryForwardId",
                table: "EmployeeLeaveConsumptionAllocations",
                columns: new[] { "EmployeeLeaveId", "LeaveConsumptionSource", "Year", "CarryForwardId" },
                unique: true,
                filter: "[CarryForwardId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeLeaveConsumptionAllocations");

            migrationBuilder.DropTable(
                name: "EmployeeLeaveCarryForwards");
        }
    }
}
