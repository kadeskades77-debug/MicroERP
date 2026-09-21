

namespace MicroERP.Application.Features.Payrolls.Reports.DTOs
{
    public class PayrollComparisonFilterDto
    {
        public int BasePeriodId { get; set; }

        public int ComparisonPeriodId { get; set; }

        public int? DepartmentId { get; set; }
    }
}
