
namespace MicroERP.Application.Features.Payrolls.Reports.Queries
{
    
    using MicroERP.Application.Common.Excel.Interfaces;
    using MicroERP.Application.Common.Excel.Models;
    using MicroERP.Application.Features.Payrolls.DTOs;
    using MicroERP.Application.Features.Payrolls.Interfaces;
    using MicroERP.Application.Features.Payrolls.Reports.DTOs;
    using MicroERP.Application.Features.Payrolls.Reports.Interfaces;
    using MicroERP.Domin.Enums;

    public class PayrollExcelExportService
     : IPayrollExcelExportService
    {
        private readonly IPayrollReportQueries _queries;
        private readonly IExcelExportService _excelExport;
        private readonly IPayrollQueries _payrollQueries;


        public PayrollExcelExportService(
            IPayrollReportQueries queries,
            IExcelExportService excelExport,
            IPayrollQueries payrollQueries)
        {
            _queries = queries;
            _excelExport = excelExport;
            _payrollQueries = payrollQueries;
        }



        public async Task<byte[]> ExportSalaryRecordsAsync(
     PayrollFilterDto filter,
     CancellationToken cancellationToken = default)
        {
            var result =
                await _payrollQueries.GetAllAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            if (data.Count == 0)
            {
                throw new InvalidOperationException(
                    "No salary records found.");
            }

            var rows =
                data
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.EmployeeName,
                    x.Period,
                    x.GrossSalary,
                    x.TotalAllowances,
                    x.TotalDeductions,
                    x.NetSalary,
                    x.Status.ToString()
                        ]
                    })
                    .ToList();

            // =========================================================
            // Total Row
            // =========================================================

            rows.Add(
                new ExcelSheetRow
                {
                    Type = ExcelRowType.Total,

                    Values =
                    [
                        "TOTAL",
                "",
                data.Sum(x => x.GrossSalary),
                data.Sum(x => x.TotalAllowances),
                data.Sum(x => x.TotalDeductions),
                data.Sum(x => x.NetSalary),
                ""
                    ]
                });

            // =========================================================
            // Excel Sheet
            // =========================================================

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Salary Records",

                    Headers =
                    [
                        "Employee",
                "Period",
                "Gross Salary",
                "Allowances",
                "Deductions",
                "Net Salary",
                "Status"
                    ],

                    Rows = rows,

                    BoldRowIndex = rows.Count - 1
                };

            return _excelExport.Export(sheet);
        }



        public async Task<byte[]> ExportPayrollSummaryAsync(
     PayrollSummaryFilterDto filter,
     CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetPayrollSummaryAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            if (data.Payrolls.Count == 0)
            {
                throw new InvalidOperationException(
                    "No payroll records found.");
            }

            var rows =
                data.Payrolls
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.EmployeeName,
                    x.Department,
                    x.GrossSalary,
                    x.TotalAllowances,
                    x.TotalOvertime,
                    x.TotalDeductions,
                    x.NetSalary,
                    x.Status.ToString()
                        ]
                    })
                    .ToList();

            // =========================================================
            // Total Row
            // =========================================================

            rows.Add(
                new ExcelSheetRow
                {
                    Type = ExcelRowType.Total,

                    Values =
                    [
                        "TOTAL",
                "",
                data.TotalGrossSalary,
                data.TotalAllowances,
                data.TotalOvertime,
                data.TotalDeductions,
                data.TotalNetSalary,
                ""
                    ]
                });

            // =========================================================
            // Excel Sheet
            // =========================================================

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Payroll Summary",

                    Headers =
                    [
                        "Employee",
                "Department",
                "Gross Salary",
                "Allowances",
                "Overtime",
                "Deductions",
                "Net Salary",
                "Status"
                    ],

                    Rows = rows,

                    BoldRowIndex = rows.Count - 1
                };

            return _excelExport.Export(sheet);
        }


        public async Task<byte[]> ExportPayrollDetailsAsync(
      PayrollDetailsFilterDto filter,
      CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetPayrollDetailsAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            if (data.Items.Count == 0)
            {
                throw new InvalidOperationException(
                    "No payroll records found.");
            }

            var rows =
                data.Items
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.ComponentName,
                    x.Type.ToString(),
                    x.Amount
                        ]
                    })
                    .ToList();

            // =========================================================
            // Net Salary
            // =========================================================

            rows.Add(
                new ExcelSheetRow
                {
                    Type = ExcelRowType.Total,

                    Values =
                    [
                        "Net Salary",
                "",
                data.NetSalary
                    ]
                });

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Payroll Details",

                    TopRows =
                    [
                        new object?[]
                {
                    "Name",
                    data.EmployeeName
                },

                new object?[]
                {
                    "Department",
                    data.Department
                },

                new object?[]
                {
                    "Period",
                    data.Period
                },

                new object?[]
                {
                    "Status",
                    data.Status.ToString()
                }
                    ],

                    SectionTitle = "Payroll Items",

                    Headers =
                    [
                        "Component",
                "Component Type",
                "Amount"
                    ],

                    Rows = rows,

                    BoldRowIndex = rows.Count - 1
                };

            return _excelExport.Export(sheet);
        }


        public async Task<byte[]> ExportEmployeePayrollHistoryAsync(
         EmployeePayrollHistoryFilterDto filter,
         CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetEmployeePayrollHistoryAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!.Items;

            if (data.Count == 0)
            {
                throw new InvalidOperationException(
                    "No payroll history found.");
            }

            var employee = data.First();

            var rows =
                data.Select(x => new ExcelSheetRow
                {
                    Type = ExcelRowType.Data,

                    Values =
                    [
                        $"{x.Month}/{x.Year}",
                x.GrossSalary,
                x.TotalAllowances,
                x.TotalOvertime,
                x.TotalDeductions,
                x.NetSalary,
                x.Status
                    ]
                })
                .ToList();

            // =========================================================
            // Total Row
            // =========================================================

            rows.Add(
                new ExcelSheetRow
                {
                    Type = ExcelRowType.Total,

                    Values =
                    [
                        "TOTAL",
                data.Sum(x => x.GrossSalary),
                data.Sum(x => x.TotalAllowances),
                data.Sum(x => x.TotalOvertime),
                data.Sum(x => x.TotalDeductions),
                data.Sum(x => x.NetSalary),
                ""
                    ]
                });

            // =========================================================
            // Excel Sheet
            // =========================================================

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Payroll History",

                    TopRows =
                    [
                        new object?[]
                {
                    "Employee Name",
                    employee.EmployeeName
                },

                new object?[]
                {
                    "Department",
                    employee.Department
                },

                new object?[]
                {
                    "Hire Date",
                    employee.HireDate
                }
                    ],

                    SectionTitle = "Payroll History",

                    Headers =
                    [
                        "Period",
                "Gross Salary",
                "Allowances",
                "Overtime",
                "Deductions",
                "Net Salary",
                "Status"
                    ],

                    Rows = rows,

                    BoldRowIndex = rows.Count - 1
                };

            return _excelExport.Export(sheet);
        }

        public async Task<byte[]> ExportPayrollStatisticsAsync(
       PayrollStatisticsFilterDto filter,
       CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetPayrollStatisticsAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            if (data.EmployeesCount == 0)
            {
                throw new InvalidOperationException(
                    "No payroll records found.");
            }

            var rows =
                new List<ExcelSheetRow>
                {
            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Period",
                    data.Period
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Gross Salary",
                    data.TotalGrossSalary
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Allowances",
                    data.TotalAllowances
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Overtime",
                    data.TotalOvertime
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Deductions",
                    data.TotalDeductions
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Net Salary",
                    data.TotalNetSalary
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Average Net Salary",
                    data.AverageNetSalary
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Highest Net Salary",
                    data.HighestNetSalary
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Lowest Net Salary",
                    data.LowestNetSalary
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Employees Count",
                    data.EmployeesCount
                ]
            },

            new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values =
                [
                    "Paid",
                    data.PaidEmployeesCount
                ]
            },

                };

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Payroll Statistics",

                    Headers =
                    [
                        "Metric",
                "Value"
                    ],

                    Rows = rows
                };

            return _excelExport.Export(sheet);
        }

        public async Task<byte[]> ExportSalaryComponentReportAsync(
        SalaryComponentReportFilterDto filter,
        CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetSalaryComponentReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            if (data.Count == 0)
            {
                throw new InvalidOperationException(
                    "No payroll records found.");
            }

            var rows =
                data
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.ComponentName,
                    x.Type.ToString(),
                    x.EmployeesCount,
                    x.TotalAmount
                        ]
                    })
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Salary Components",

                    Headers =
                    [
                        "Component Name",
                "Type",
                "Employees Count",
                "Total Amount"
                    ],

                    Rows = rows
                };

            return _excelExport.Export(sheet);
        }

        public async Task<byte[]> ExportAttendanceDeductionReportAsync(
      AttendanceDeductionReportFilterDto filter,
      CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetAttendanceDeductionReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            if (data.Count == 0)
            {
                throw new InvalidOperationException(
                    "No attendance deduction records found.");
            }

            var rows =
                data
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.EmployeeName,
                    x.Department,
                    x.AbsentDays,
                    x.LateMinutes,
                    x.EarlyLeaveMinutes,
                    x.LostTimeMinutes,
                    x.DeductionAmount
                        ]
                    })
                    .ToList();

            // =========================================================
            // Total Row
            // =========================================================

            rows.Add(
                new ExcelSheetRow
                {
                    Type = ExcelRowType.Total,

                    Values =
                    [
                        "TOTAL",
                "",
                data.Sum(x => x.AbsentDays),
                data.Sum(x => x.LateMinutes),
                data.Sum(x => x.EarlyLeaveMinutes),
                data.Sum(x => x.LostTimeMinutes),
                data.Sum(x => x.DeductionAmount)
                    ]
                });

            // =========================================================
            // Excel Sheet
            // =========================================================

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Attendance Deductions",

                    Headers =
                    [
                        "Employee",
                "Department",
                "Absent Days",
                "Late Minutes",
                "Early Leave Minutes",
                "Lost Time Minutes",
                "Deduction Amount"
                    ],

                    Rows = rows,

                    BoldRowIndex = rows.Count - 1
                };

            return _excelExport.Export(sheet);
        }

        public async Task<byte[]> ExportAdjustmentReportAsync(
      AdjustmentReportFilterDto filter,
      CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetAdjustmentReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            // D4 (export empty-data contract): the query stays
            // Success-on-empty (D2), so the export service owns the guard.
            if (data.Count == 0)
            {
                throw new InvalidOperationException(
                    "No adjustment records found.");
            }

            var rows =
                data
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.EmployeeName,
                    x.Department,
                    x.SalaryComponentName ?? "",
                    x.Type.ToString(),
                    x.Title,
                    x.Amount,
                    x.Notes ?? "",
                    x.IsApplied ? "Yes" : "No"
                        ]
                    })
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Adjustments",

                    Headers =
                    [
                        "Employee",
                "Department",
                "Salary Component",
                "Type",
                "Title",
                "Amount",
                "Notes",
                "Applied"
                    ],

                    Rows = rows
                };

            return _excelExport.Export(sheet);
        }

        public async Task<byte[]> ExportBankTransferReportAsync(
     BankTransferReportFilterDto filter,
     CancellationToken cancellationToken = default,
     bool includeBankDetails = false)
        {
            var result =
                await _queries.GetBankTransferReportAsync(
                    filter,
                    cancellationToken,
                    includeBankDetails);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            // D4 (export empty-data contract): the query stays
            // Success-on-empty (D2), so the export service owns the guard.
            if (data.Employees.Count == 0)
            {
                throw new InvalidOperationException(
                    "No payroll records found.");
            }

            var rows =
                data.Employees
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.EmployeeName,
                    x.BankName ?? "",
                    x.AccountNumber ?? "",
                    x.IBAN ?? "",
                    x.Amount,
                    x.Status.ToString()
                        ]
                    })
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Bank Transfer",

                    Headers =
                    [
                        "Employee",
                "Bank Name",
                "Account Number",
                "IBAN",
                "Amount",
                "Status"
                    ],

                    Rows = rows
                };

            return _excelExport.Export(sheet);
        }

        public async Task<byte[]> ExportPayrollTrendAsync(
            PayrollTrendFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetPayrollTrendAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            if (data.Count == 0)
            {
                throw new InvalidOperationException(
                    "No payroll trend data found for this year.");
            }

            var rows =
                data
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.Period,
                    x.TotalGrossSalary,
                    x.TotalNetSalary,
                    x.TotalDeductions,
                    x.TotalOvertime
                        ]
                    })
                    .ToList();

            var sheet =
                new ExcelSheetData
                {
                    SheetName = "Payroll Trend",

                    TopRows =
                    [
                        new object?[]
                {
                    "Year",
                    filter.Year
                }
                    ],

                    Headers =
                    [
                        "Period",
                "Gross Salary",
                "Net Salary",
                "Deductions",
                "Overtime"
                    ],

                    Rows = rows
                };

            return _excelExport.Export(sheet);
        }

        public async Task<byte[]> ExportPayrollReconciliationAsync(
            PayrollReconciliationFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetPayrollReconciliationAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            var summary = data.Summary;

            var summaryRows =
                new List<ExcelSheetRow>
                {
                    SummaryRow("Period", data.PeriodName),
                    SummaryRow("Period Status", data.PeriodStatus.ToString()),
                    SummaryRow("Total Expected Employees", summary.TotalExpectedEmployees),
                    SummaryRow("Total Payroll Records", summary.TotalPayrollRecords),
                    SummaryRow("Matched", summary.MatchedCount),
                    SummaryRow("Mismatched", summary.MismatchedCount),
                    SummaryRow("Missing Records", summary.MissingRecordsCount),
                    SummaryRow("Duplicate Records", summary.DuplicateRecordsCount),
                    SummaryRow("Total Errors", summary.TotalErrors),
                    SummaryRow("Total Warnings", summary.TotalWarnings),
                    SummaryRow("Aggregate Gross Salary", summary.AggregateGrossSalary),
                    SummaryRow("Aggregate Allowances", summary.AggregateAllowances),
                    SummaryRow("Aggregate Overtime", summary.AggregateOvertime),
                    SummaryRow("Aggregate Deductions", summary.AggregateDeductions),
                    SummaryRow("Aggregate Net Salary", summary.AggregateNetSalary),
                    SummaryRow("Aggregate Bank Transfer", summary.AggregateBankTransferAmount),
                    SummaryRow("Reconciled At", data.ReconciledAt.ToString("dd/MM/yyyy HH:mm"))
                };

            var summarySheet =
                new ExcelSheetData
                {
                    SheetName = "Summary",

                    Headers =
                    [
                        "Metric",
                "Value"
                    ],

                    Rows = summaryRows
                };

            var employeeRows =
                data.Employees
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.EmployeeName,
                    x.Department,
                    x.PayrollStatus?.ToString() ?? "",
                    x.GrossSalary,
                    x.TotalAllowances,
                    x.TotalOvertime,
                    x.TotalDeductions,
                    x.NetSalary,
                    x.BankTransferAmount,
                    x.ReconciliationStatus,
                    x.ErrorCount,
                    x.WarningCount
                        ]
                    })
                    .ToList();

            var employeesSheet =
                new ExcelSheetData
                {
                    SheetName = "Employees",

                    Headers =
                    [
                        "Employee",
                "Department",
                "Payroll Status",
                "Gross Salary",
                "Allowances",
                "Overtime",
                "Deductions",
                "Net Salary",
                "Bank Transfer",
                "Reconciliation Status",
                "Errors",
                "Warnings"
                    ],

                    Rows = employeeRows
                };

            var issueRows =
                data.Issues
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.Code,
                    x.Severity,
                    x.Category,
                    x.Message,
                    x.EmployeeName ?? ""
                        ]
                    })
                    .ToList();

            var issuesSheet =
                new ExcelSheetData
                {
                    SheetName = "Issues",

                    Headers =
                    [
                        "Code",
                "Severity",
                "Category",
                "Message",
                "Employee"
                    ],

                    Rows = issueRows
                };

            return _excelExport.Export(
                new[]
                {
                    summarySheet,
                    employeesSheet,
                    issuesSheet
                });
        }

        public async Task<byte[]> ExportPayrollComparisonAsync(
            PayrollComparisonFilterDto filter,
            CancellationToken cancellationToken = default)
        {
            var result =
                await _queries.GetPayrollComparisonAsync(
                    filter,
                    cancellationToken);

            if (!result.Success)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            var data = result.Data!;

            if (data.EmployeeComparisons.Count == 0)
            {
                throw new InvalidOperationException(
                    "No payroll records found.");
            }

            var summarySheet =
                new ExcelSheetData
                {
                    SheetName = "Summary",

                    Headers =
                    [
                        "Metric",
                "Value"
                    ],

                    Rows =
                    [
                        SummaryRow("Base Period", data.BasePeriod.PeriodName),
                    SummaryRow("Comparison Period", data.ComparisonPeriod.PeriodName),
                    SummaryRow("Base Employees Count", data.BasePeriod.EmployeesCount),
                    SummaryRow("Comparison Employees Count", data.ComparisonPeriod.EmployeesCount),
                    SummaryRow("Added Employees", data.Summary.AddedEmployeesCount),
                    SummaryRow("Removed Employees", data.Summary.RemovedEmployeesCount),
                    SummaryRow("Changed Employees", data.Summary.ChangedEmployeesCount),
                    SummaryRow("Unchanged Employees", data.Summary.UnchangedEmployeesCount),
                    SummaryRow("Total Common Employees", data.Summary.TotalCommonEmployees),
                    SummaryRow("Compared At", data.ComparedAt.ToString("dd/MM/yyyy HH:mm"))
                    ]
                };

            var metricRows =
                data.AggregateMetrics
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.MetricName,
                    x.BaseValue,
                    x.ComparisonValue,
                    x.AbsoluteVariance,
                    x.PercentageVariance
                        ]
                    })
                    .ToList();

            var metricsSheet =
                new ExcelSheetData
                {
                    SheetName = "Aggregate Metrics",

                    Headers =
                    [
                        "Metric",
                "Base Value",
                "Comparison Value",
                "Absolute Variance",
                "Percentage Variance"
                    ],

                    Rows = metricRows
                };

            var employeeRows =
                data.EmployeeComparisons
                    .Select(x => new ExcelSheetRow
                    {
                        Type = ExcelRowType.Data,

                        Values =
                        [
                            x.EmployeeName,
                    x.Department,
                    x.ComparisonStatus,
                    x.BaseGrossSalary,
                    x.ComparisonGrossSalary,
                    x.GrossSalaryVariance,
                    x.BaseTotalAllowances,
                    x.ComparisonTotalAllowances,
                    x.AllowancesVariance,
                    x.BaseTotalOvertime,
                    x.ComparisonTotalOvertime,
                    x.OvertimeVariance,
                    x.BaseTotalDeductions,
                    x.ComparisonTotalDeductions,
                    x.DeductionsVariance,
                    x.BaseNetSalary,
                    x.ComparisonNetSalary,
                    x.NetSalaryVariance,
                    x.NetSalaryPercentageVariance
                        ]
                    })
                    .ToList();

            var employeesSheet =
                new ExcelSheetData
                {
                    SheetName = "Employee Comparison",

                    Headers =
                    [
                        "Employee",
                "Department",
                "Status",
                "Base Gross",
                "Comparison Gross",
                "Gross Variance",
                "Base Allowances",
                "Comparison Allowances",
                "Allowances Variance",
                "Base Overtime",
                "Comparison Overtime",
                "Overtime Variance",
                "Base Deductions",
                "Comparison Deductions",
                "Deductions Variance",
                "Base Net",
                "Comparison Net",
                "Net Variance",
                "Net % Variance"
                    ],

                    Rows = employeeRows
                };

            return _excelExport.Export(
                new[]
                {
                    summarySheet,
                    metricsSheet,
                    employeesSheet
                });
        }

        private static ExcelSheetRow SummaryRow(
            string label,
            object? value)
        {
            return new ExcelSheetRow
            {
                Type = ExcelRowType.Summary,

                Values = [label, value]
            };
        }
    }
}
