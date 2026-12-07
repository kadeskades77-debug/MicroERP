using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpecialLeaveOperationSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmployeeSpecialLeaveOperationSnapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SpecialLeaveId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    OperationCorrelationReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AppliedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeSpecialLeaveOperationSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeSpecialLeaveOperationSnapshots_EmployeeSpecialLeaves_SpecialLeaveId",
                        column: x => x.SpecialLeaveId,
                        principalTable: "EmployeeSpecialLeaves",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EmployeeSpecialLeaveOperationSnapshots_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeSpecialLeaveSnapshotBalanceImpacts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SnapshotId = table.Column<int>(type: "int", nullable: false),
                    LeaveType = table.Column<int>(type: "int", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    RestoredDays = table.Column<int>(type: "int", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeSpecialLeaveSnapshotBalanceImpacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeSpecialLeaveSnapshotBalanceImpacts_EmployeeSpecialLeaveOperationSnapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "EmployeeSpecialLeaveOperationSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeSpecialLeaveSnapshotCancellations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SnapshotId = table.Column<int>(type: "int", nullable: false),
                    EmployeeLeaveId = table.Column<int>(type: "int", nullable: false),
                    PriorStatus = table.Column<int>(type: "int", nullable: false),
                    CancelledOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeSpecialLeaveSnapshotCancellations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeSpecialLeaveSnapshotCancellations_EmployeeLeaves_EmployeeLeaveId",
                        column: x => x.EmployeeLeaveId,
                        principalTable: "EmployeeLeaves",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeSpecialLeaveSnapshotCancellations_EmployeeSpecialLeaveOperationSnapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "EmployeeSpecialLeaveOperationSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeSpecialLeaveSnapshotOverlaps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SnapshotId = table.Column<int>(type: "int", nullable: false),
                    EmployeeLeaveId = table.Column<int>(type: "int", nullable: false),
                    LeaveType = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_EmployeeSpecialLeaveSnapshotOverlaps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeSpecialLeaveSnapshotOverlaps_EmployeeLeaves_EmployeeLeaveId",
                        column: x => x.EmployeeLeaveId,
                        principalTable: "EmployeeLeaves",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeSpecialLeaveSnapshotOverlaps_EmployeeSpecialLeaveOperationSnapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "EmployeeSpecialLeaveOperationSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveOperationSnapshots_EmployeeId",
                table: "EmployeeSpecialLeaveOperationSnapshots",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveOperationSnapshots_SpecialLeaveId",
                table: "EmployeeSpecialLeaveOperationSnapshots",
                column: "SpecialLeaveId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveSnapshotBalanceImpacts_SnapshotId",
                table: "EmployeeSpecialLeaveSnapshotBalanceImpacts",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveSnapshotBalanceImpacts_SnapshotId_LeaveType_Year",
                table: "EmployeeSpecialLeaveSnapshotBalanceImpacts",
                columns: new[] { "SnapshotId", "LeaveType", "Year" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveSnapshotCancellations_EmployeeLeaveId",
                table: "EmployeeSpecialLeaveSnapshotCancellations",
                column: "EmployeeLeaveId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveSnapshotCancellations_SnapshotId",
                table: "EmployeeSpecialLeaveSnapshotCancellations",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveSnapshotCancellations_SnapshotId_EmployeeLeaveId",
                table: "EmployeeSpecialLeaveSnapshotCancellations",
                columns: new[] { "SnapshotId", "EmployeeLeaveId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveSnapshotOverlaps_EmployeeLeaveId",
                table: "EmployeeSpecialLeaveSnapshotOverlaps",
                column: "EmployeeLeaveId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveSnapshotOverlaps_SnapshotId",
                table: "EmployeeSpecialLeaveSnapshotOverlaps",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSpecialLeaveSnapshotOverlaps_SnapshotId_EmployeeLeaveId_LeaveType",
                table: "EmployeeSpecialLeaveSnapshotOverlaps",
                columns: new[] { "SnapshotId", "EmployeeLeaveId", "LeaveType" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeSpecialLeaveSnapshotBalanceImpacts");

            migrationBuilder.DropTable(
                name: "EmployeeSpecialLeaveSnapshotCancellations");

            migrationBuilder.DropTable(
                name: "EmployeeSpecialLeaveSnapshotOverlaps");

            migrationBuilder.DropTable(
                name: "EmployeeSpecialLeaveOperationSnapshots");
        }
    }
}
