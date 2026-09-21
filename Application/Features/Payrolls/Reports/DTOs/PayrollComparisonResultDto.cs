

namespace MicroERP.Application.Features.Payrolls.Reports.DTOs
{
    public class PayrollComparisonResultDto
    {
        public PayrollComparisonPeriodDto BasePeriod { get; set; } = null!;

        public PayrollComparisonPeriodDto ComparisonPeriod { get; set; } = null!;

        public List<PayrollComparisonMetricDto> AggregateMetrics { get; set; } = new();

        public List<PayrollComparisonEmployeeDto> EmployeeComparisons { get; set; } = new();

        public PayrollComparisonSummaryDto Summary { get; set; } = null!;

        public DateTime ComparedAt { get; set; }
    }

    public class PayrollComparisonPeriodDto
    {
        public int PeriodId { get; set; }

        public string PeriodName { get; set; } = null!;

        public int Year { get; set; }

        public int Month { get; set; }

        public int EmployeesCount { get; set; }
    }

    public class PayrollComparisonMetricDto
    {
        public string MetricName { get; set; } = null!;

        public decimal BaseValue { get; set; }

        public decimal ComparisonValue { get; set; }

        public decimal AbsoluteVariance { get; set; }

        public decimal? PercentageVariance { get; set; }
    }

    public class PayrollComparisonEmployeeDto
    {
        public int EmployeeId { get; set; }

        public string EmployeeName { get; set; } = null!;

        public string Department { get; set; } = null!;

        public string ComparisonStatus { get; set; } = null!;

        public decimal? BaseGrossSalary { get; set; }

        public decimal? ComparisonGrossSalary { get; set; }

        public decimal? GrossSalaryVariance { get; set; }

        public decimal? BaseTotalAllowances { get; set; }

        public decimal? ComparisonTotalAllowances { get; set; }

        public decimal? AllowancesVariance { get; set; }

        public decimal? BaseTotalOvertime { get; set; }

        public decimal? ComparisonTotalOvertime { get; set; }

        public decimal? OvertimeVariance { get; set; }

        public decimal? BaseTotalDeductions { get; set; }

        public decimal? ComparisonTotalDeductions { get; set; }

        public decimal? DeductionsVariance { get; set; }

        public decimal? BaseNetSalary { get; set; }

        public decimal? ComparisonNetSalary { get; set; }

        public decimal? NetSalaryVariance { get; set; }

        public decimal? NetSalaryPercentageVariance { get; set; }
    }

    public class PayrollComparisonSummaryDto
    {
        public int AddedEmployeesCount { get; set; }

        public int RemovedEmployeesCount { get; set; }

        public int ChangedEmployeesCount { get; set; }

        public int UnchangedEmployeesCount { get; set; }

        public int TotalCommonEmployees { get; set; }
    }
}
