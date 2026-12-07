namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto
{
    public class HistoryReportRowDto
    {
        public int Year { get; set; }

        public int Month { get; set; }

        public string PeriodLabel { get; set; } = null!;

        public decimal TotalScore { get; set; }

        public MicroERP.Domin.Enums.FinalRate FinalRate { get; set; }
    }
}
