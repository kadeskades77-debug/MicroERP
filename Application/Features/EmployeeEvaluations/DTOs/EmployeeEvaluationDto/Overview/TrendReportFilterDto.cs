using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    // =========================================================
    // Trend Report Filter (Overview Group 4 - Phase B)
    // Exactly six selectors: the required Year, the bucket
    // granularity (Period) and the optional narrowing sub-
    // selectors Month/Quarter/HalfYear + DepartmentId.
    // Coordinator decisions: NO From/To dates (D5 - never), NO
    // Status selector (scope is Approved-only by design), NO
    // TemplateId selector in v1, NO paging (a trend chart is not
    // a paged list). Omitted narrowing selector = ALL buckets of
    // that granularity within the year (design §8 §2.4 - the
    // T-specific relaxation of "Month required for Monthly").
    // =========================================================

    public class TrendReportFilterDto
    {
        public int Year { get; set; }

        public EvaluationReportPeriod Period { get; set; } = EvaluationReportPeriod.Monthly;

        public int? Month { get; set; }

        public int? Quarter { get; set; }

        public int? HalfYear { get; set; }

        public int? DepartmentId { get; set; }
    }
}
