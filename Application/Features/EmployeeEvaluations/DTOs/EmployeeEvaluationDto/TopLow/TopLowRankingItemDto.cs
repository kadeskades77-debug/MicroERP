using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.TopLow
{
    public class TopLowRankingItemDto
    {
        public int EmployeeId { get; set; }

        public string EmployeeName { get; set; } = string.Empty;

        public int DepartmentId { get; set; }

        public string DepartmentName { get; set; } = string.Empty;

        public string DepartmentNameAr { get; set; } = string.Empty;

        public decimal Score { get; set; }

        public int Rank { get; set; }

        public EvaluationRankingType Type { get; set; }
    }
}
