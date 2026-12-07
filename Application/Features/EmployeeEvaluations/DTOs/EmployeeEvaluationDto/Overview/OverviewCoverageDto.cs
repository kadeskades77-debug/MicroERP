namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    public class OverviewCoverageDto
    {
        public int EligibleEmployees { get; set; }

        public int ClosedPeriodsInScope { get; set; }

        public int Opportunities { get; set; }

        public int CoveredOpportunities { get; set; }

        public decimal? CompletionRate { get; set; }

        public int UniqueEmployeesEvaluated { get; set; }
    }
}
