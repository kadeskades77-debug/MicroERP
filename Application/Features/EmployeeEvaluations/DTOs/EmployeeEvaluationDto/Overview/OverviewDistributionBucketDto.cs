using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.EmployeeEvaluations.DTOs.EmployeeEvaluationDto.Overview
{
    public class OverviewDistributionBucketDto
    {
        public FinalRate FinalRate { get; set; }

        public int Count { get; set; }

        public decimal? Share { get; set; }
    }
}
