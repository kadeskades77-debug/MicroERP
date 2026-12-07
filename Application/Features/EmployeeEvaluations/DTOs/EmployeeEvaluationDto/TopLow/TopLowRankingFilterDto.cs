using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow
{
    public class TopLowRankingFilterDto
    {
        public EvaluationRankingType Type { get; set; }

        public EvaluationReportPeriod Period { get; set; }

        public int Year { get; set; }

        public int? Month { get; set; }

        public int? Quarter { get; set; }

        public int? HalfYear { get; set; }

        public int? DepartmentId { get; set; }

        public int? Count { get; set; }
    }
}
