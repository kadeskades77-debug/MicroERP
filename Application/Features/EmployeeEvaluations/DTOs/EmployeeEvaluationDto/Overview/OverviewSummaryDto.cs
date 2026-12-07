namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    // =========================================================
    // Summary KPI Response (Overview Group 1)
    // KPI-1 is per-template (Q5/P13): one OverviewTemplateAverageDto
    // entry per Evaluation Template present in the in-scope set -
    // never a single blended cross-template value. An empty scope
    // yields an EMPTY TemplateAverages list (Q6.5: never a
    // 0-valued average entry). KPI-2 TotalEvaluations and KPI-3
    // EvaluatedEmployees are true backend counts (0 is the
    // truthful count on an empty scope; the presentation layer
    // applies Q6.5). KPI-4 Coverage Rate is OMITTED from Summary
    // (approved decision) and HighestScore/LowestScore are
    // indicative-only - neither appears here.
    // =========================================================

    public class OverviewSummaryDto
    {
        public List<OverviewTemplateAverageDto> TemplateAverages { get; set; }
            = new List<OverviewTemplateAverageDto>();

        public int TotalEvaluations { get; set; }

        public int EvaluatedEmployees { get; set; }
    }

    // =========================================================
    // Per-Template Average Score (KPI-1, Q5 equal weight)
    // AverageScore = Math.Round(mean of per-employee means, 2)
    // inside THIS template only. TemplateName is resolved through
    // a separate IgnoreQueryFilters lookup (E4/PV9: a
    // soft-deleted template still shows its original name) and is
    // null when the template row cannot be resolved.
    // =========================================================

    public class OverviewTemplateAverageDto
    {
        public int TemplateId { get; set; }

        public string? TemplateName { get; set; }

        public decimal AverageScore { get; set; }
    }
}
