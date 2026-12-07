using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    // =========================================================
    // Summary KPI Filter (Overview Group 1)
    // D5 contract: period selectors only - exactly
    // Year/Period/Month/Quarter/HalfYear plus the two optional
    // narrowing selectors TemplateId/DepartmentId of the design
    // §8.2 sketch (`summary?Year=&Period=&Month=[&TemplateId=]
    // [&DepartmentId=]`). NO From/To date fields (D5), NO Status
    // (scope is Approved-only by design), NO paging (a KPI card
    // row is not a paged list).
    // =========================================================

    public class OverviewSummaryFilterDto
    {
        public int Year { get; set; }

        public EvaluationReportPeriod Period { get; set; } = EvaluationReportPeriod.Monthly;

        public int? Month { get; set; }

        public int? Quarter { get; set; }

        public int? HalfYear { get; set; }

        public int? TemplateId { get; set; }

        public int? DepartmentId { get; set; }
    }
}
