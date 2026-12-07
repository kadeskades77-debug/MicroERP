using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261013120000_AddJobApplicationReference")]
    public partial class AddJobApplicationReference : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence<int>(
                name: "ApplicationReferenceSequence",
                schema: "dbo",
                startValue: 1,
                incrementBy: 1);

            migrationBuilder.AddColumn<string>(
                name: "Reference",
                table: "JobApplications",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobApplications_Reference",
                table: "JobApplications",
                column: "Reference",
                unique: true,
                filter: "[Reference] IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JobApplications_Reference",
                table: "JobApplications");

            migrationBuilder.DropColumn(
                name: "Reference",
                table: "JobApplications");

            migrationBuilder.DropSequence(
                name: "ApplicationReferenceSequence",
                schema: "dbo");
        }
    }
}
