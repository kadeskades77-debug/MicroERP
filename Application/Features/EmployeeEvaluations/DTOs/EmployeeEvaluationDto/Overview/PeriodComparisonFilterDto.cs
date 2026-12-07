using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    // =========================================================
    // Period Comparison Filter (Overview Group 4)
    // Exactly five selectors - the approved family shape shared
    // with DepartmentSummaryFilterDto / OverviewCoverageFilterDto:
    // the required Year, the period granularity (Period) and the
    // optional narrowing sub-selectors Month/Quarter/HalfYear.
    // Binding contract (proposal section 2 / section 4.4):
    //   - NO DepartmentId (V1 org-wide scope, 2026-11-21);
    //   - NO From-To dates (D5 - the client never sends a range,
    //     the previous period is derived server-side per PC-Q3);
    //   - NO Status selector (the population is Approved-only
    //     server-side, D1/Q3);
    //   - NO paging (a comparison is not a paged list);
    //   - NO TemplateId (per-template comparison is always the
    //     union of both periods' templates, R3/PC-Q4).
    // =========================================================

    public class PeriodComparisonFilterDto
    {
        public int Year { get; set; }

        public EvaluationReportPeriod Period { get; set; } = EvaluationReportPeriod.Monthly;

        public int? Month { get; set; }

        public int? Quarter { get; set; }

        public int? HalfYear { get; set; }
    }
}
