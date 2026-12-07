using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    // =========================================================
    // Department Summary Filter (Overview Group 3)
    // Same D5 contract as the Overview filter family: period
    // selectors only. Exactly Year/Period/Month/Quarter/HalfYear -
    // NO From-To dates, NO Status, NO TemplateId, NO DepartmentId,
    // NO paging. The department dimension is an output grouping,
    // never an input selection.
    // =========================================================

    public class DepartmentSummaryFilterDto
    {
        public int Year { get; set; }

        public EvaluationReportPeriod Period { get; set; } = EvaluationReportPeriod.Monthly;

        public int? Month { get; set; }

        public int? Quarter { get; set; }

        public int? HalfYear { get; set; }
    }
}
