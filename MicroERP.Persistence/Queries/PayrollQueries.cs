using AutoMapper;
using AutoMapper.QueryableExtensions;
using MicroERP.Application.Common.Extensions;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Common.Utils;
using MicroERP.Application.Features.Payrolls.DTOs;
using MicroERP.Application.Features.Payrolls.Interfaces;
using MicroERP.Domin.Entities.Payrolls;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Queries
{
    public class PayrollQueries : IPayrollQueries
    {
        private readonly ApplicationDbContext _context;
        private readonly IMapper _mapper;


        public PayrollQueries(
            ApplicationDbContext context,
            IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }



        public async Task<Result<List<PayrollPeriodDto>>> GetPeriodsAsync(
            CancellationToken cancellationToken)
        {
            var data = await _context.PayrollPeriods
                .OrderByDescending(x => x.Year)
                .ThenByDescending(x => x.Month)
                .ProjectTo<PayrollPeriodDto>(_mapper.ConfigurationProvider)
                .ToListAsync(cancellationToken);


            return Result<List<PayrollPeriodDto>>.Succeeded(data);
        }

        public async Task<Result<PayrollPeriodDto?>> GetPeriodByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
        {
            var period =
                await _context.PayrollPeriods
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == id,
                        cancellationToken);

            if (period == null)
            {
                return Result<PayrollPeriodDto>
                    .Failure("Payroll period not found.");
            }

            var result =
                new PayrollPeriodDto
                {
                    Id = period.Id,
                    Year = period.Year,
                    Month = period.Month,
                    StartDate = period.StartDate,
                    EndDate = period.EndDate,
                    Status = period.Status
                };

            return Result<PayrollPeriodDto>
                .Succeeded(result);
        }




        public async Task<Result<List<PayrollListDto>>> GetByPeriodAsync(
            int periodId,
            CancellationToken cancellationToken)
        {

            var exists = await _context.PayrollPeriods
                .AnyAsync(
                    x => x.Id == periodId,
                    cancellationToken);


            if (!exists)
                return Result<List<PayrollListDto>>
                    .Failure("Payroll period not found");



            var data = await _context.Payrolls
                .Where(x => x.PayrollPeriodId == periodId)
                .OrderBy(x => x.Employee.User.FullName)
                .ProjectTo<PayrollListDto>(
                    _mapper.ConfigurationProvider)
                .ToListAsync(cancellationToken);



            return Result<List<PayrollListDto>>
                .Succeeded(data);
        }




        public async Task<Result<PayrollDetailsDto>> GetDetailsAsync(
            int payrollId,
            CancellationToken cancellationToken)
        {

            var data = await _context.Payrolls
                .Where(x => x.Id == payrollId)
                .ProjectTo<PayrollDetailsDto>(
                    _mapper.ConfigurationProvider)
                .FirstOrDefaultAsync(cancellationToken);



            if (data == null)
            {
                return Result<PayrollDetailsDto>
                    .Failure("Payroll not found");
            }


            return Result<PayrollDetailsDto>
                .Succeeded(data);
        }



        public async Task<Result<List<PayrollListDto>>> GetByEmployeeAsync(int employeeId,
           CancellationToken cancellationToken)
        {
            var data = await _context.Payrolls
                .Where(x => x.EmployeeId == employeeId)
                .ProjectTo<PayrollListDto>(
                    _mapper.ConfigurationProvider)
                .ToListAsync(cancellationToken);


            return Result<List<PayrollListDto>>
                .Succeeded(data);
        }



        public async Task<Result<List<PayrollListDto>>> GetPaidPayrollsAsync(
           CancellationToken cancellationToken)
        {
            var data = await _context.Payrolls
                .Where(x =>
                    x.Status == PayrollStatus.Paid)
                .ProjectTo<PayrollListDto>(
                    _mapper.ConfigurationProvider)
                .ToListAsync(cancellationToken);


            return Result<List<PayrollListDto>>
                .Succeeded(data);
        }


        public async Task<Result<PayslipDto>> GetPayslipAsync(int payrollId,
       CancellationToken cancellationToken)
        {
            var data = await _context.Payrolls
                .Where(x => x.Id == payrollId)
                .ProjectTo<PayslipDto>(
                    _mapper.ConfigurationProvider)
                .FirstOrDefaultAsync(cancellationToken);



            if (data == null)
            {
                return Result<PayslipDto>
                    .Failure("Payroll not found");
            }



            return Result<PayslipDto>
                .Succeeded(data);
        }


        public async Task<Result<PagedResult<PayrollListDto>>> GetPagedAsync(
            PayrollFilterDto filter,
            CancellationToken cancellationToken)
        {
            var query =
                ApplyFilter(
                    _context.Payrolls.AsQueryable(),
                    filter);



            var request = new PagedRequest
            {
                PageNumber = filter.PageNumber,
                PageSize = filter.PageSize
            };



            var result = await query
                .OrderByDescending(x => x.Id)
                .ProjectTo<PayrollListDto>(
                    _mapper.ConfigurationProvider)
                .ToPagedResultAsync(
                    request,
                    cancellationToken);



            return Result<PagedResult<PayrollListDto>>
                .Succeeded(result);
        }



        public async Task<Result<List<PayrollListDto>>> GetAllAsync(
            PayrollFilterDto filter,
            CancellationToken cancellationToken)
        {
            var data = await ApplyFilter(
                    _context.Payrolls.AsQueryable(),
                    filter)
                .OrderByDescending(x => x.Id)
                .ProjectTo<PayrollListDto>(
                    _mapper.ConfigurationProvider)
                .ToListAsync(cancellationToken);



            return Result<List<PayrollListDto>>
                .Succeeded(data);
        }



        private static IQueryable<Payroll> ApplyFilter(
            IQueryable<Payroll> query,
            PayrollFilterDto filter)
        {
            if (filter.PeriodId.HasValue)
            {
                query = query.Where(x =>
                    x.PayrollPeriodId == filter.PeriodId.Value);
            }



            if (filter.EmployeeId.HasValue)
            {
                query = query.Where(x =>
                    x.EmployeeId == filter.EmployeeId.Value);
            }



            if (filter.DepartmentId.HasValue)
            {
                query = query.Where(x =>
                    x.Employee.DepartmentId == filter.DepartmentId.Value);
            }



            if (filter.Status.HasValue)
            {
                query = query.Where(x =>
                    x.Status == filter.Status.Value);
            }



            return query;
        }

        public async Task<Result<PayrollValidationResultDto>> ValidatePeriodAsync(
            int periodId,
            CancellationToken cancellationToken)
        {
            var issues = new List<PayrollValidationIssueDto>();

            var period = await _context.PayrollPeriods
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == periodId,
                    cancellationToken);

            if (period is null)
            {
                issues.Add(new PayrollValidationIssueDto
                {
                    Code = "PERIOD_NOT_FOUND",
                    Severity = "Error",
                    Message = "Payroll period was not found.",
                    Category = "Period"
                });

                return BuildResult(periodId, "N/A", issues);
            }

            var periodName = $"{period.Year} - {period.Month}";

            // ── Period checks ────────────────────────────────

            if (period.Status == PayrollPeriodStatus.Closed)
            {
                issues.Add(new PayrollValidationIssueDto
                {
                    Code = "PERIOD_CLOSED",
                    Severity = "Error",
                    Message = "Payroll period is already closed.",
                    Category = "Period"
                });
            }
            else
            {
                issues.Add(new PayrollValidationIssueDto
                {
                    Code = "PERIOD_OPEN",
                    Severity = "Passed",
                    Message = "Payroll period is open and ready for processing.",
                    Category = "Period"
                });
            }

            if (period.StartDate > period.EndDate)
            {
                issues.Add(new PayrollValidationIssueDto
                {
                    Code = "PERIOD_DATES_INVALID",
                    Severity = "Error",
                    Message = "Payroll period start date is after end date.",
                    Category = "Period"
                });
            }
            else
            {
                issues.Add(new PayrollValidationIssueDto
                {
                    Code = "PERIOD_DATES_VALID",
                    Severity = "Passed",
                    Message = "Payroll period dates are valid.",
                    Category = "Period"
                });
            }

            // ── Employee checks ──────────────────────────────

            var employees = await _context.Employees
                .AsNoTracking()
                .Where(x => x.Status == EmployeeStatus.Active)
                .Select(x => new { x.Id, x.User.FullName })
                .ToListAsync(cancellationToken);

            if (employees.Count == 0)
            {
                issues.Add(new PayrollValidationIssueDto
                {
                    Code = "NO_ACTIVE_EMPLOYEES",
                    Severity = "Error",
                    Message = "No active employees were found.",
                    Category = "Employee"
                });
            }
            else
            {
                issues.Add(new PayrollValidationIssueDto
                {
                    Code = "ACTIVE_EMPLOYEES_EXIST",
                    Severity = "Passed",
                    Message = $"{employees.Count} active employee(s) found.",
                    Category = "Employee"
                });
            }

            // ── Per-employee checks ──────────────────────────

            var employeeIds = employees.Select(e => e.Id).ToList();

            var bankAccounts = await _context.EmployeeBankAccounts
                .AsNoTracking()
                .Where(x => employeeIds.Contains(x.EmployeeId)
                    && x.IsActive && x.IsPrimary)
                .Select(x => new
                {
                    x.EmployeeId,
                    x.BankName,
                    x.AccountNumber,
                    x.IBAN
                })
                .ToListAsync(cancellationToken);

            var bankAccountMap = bankAccounts
                .GroupBy(x => x.EmployeeId)
                .ToDictionary(g => g.Key, g => g.First());

            var salaryComponents = await _context.EmployeeSalaryComponents
                .AsNoTracking()
                .Where(x => employeeIds.Contains(x.EmployeeId)
                    && x.IsActiveComponent)
                .Select(x => new { x.EmployeeId })
                .Distinct()
                .ToListAsync(cancellationToken);

            var employeeWithSalary = salaryComponents
                .Select(x => x.EmployeeId)
                .ToHashSet();

            foreach (var employee in employees)
            {
                var empName = employee.FullName;

                // Bank account check
                if (!bankAccountMap.TryGetValue(employee.Id, out var bankAccount))
                {
                    issues.Add(new PayrollValidationIssueDto
                    {
                        Code = "BANK_ACCOUNT_MISSING",
                        Severity = "Error",
                        Message = $"Employee '{empName}' does not have an active primary bank account.",
                        Category = "BankAccount",
                        EmployeeId = employee.Id,
                        EmployeeName = empName
                    });
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(bankAccount.BankName))
                    {
                        issues.Add(new PayrollValidationIssueDto
                        {
                            Code = "BANK_NAME_MISSING",
                            Severity = "Warning",
                            Message = $"Employee '{empName}' primary bank account does not have a bank name.",
                            Category = "BankAccount",
                            EmployeeId = employee.Id,
                            EmployeeName = empName
                        });
                    }

                    if (string.IsNullOrWhiteSpace(bankAccount.AccountNumber)
                        && string.IsNullOrWhiteSpace(bankAccount.IBAN))
                    {
                        issues.Add(new PayrollValidationIssueDto
                        {
                            Code = "BANK_ACCOUNT_NUMBER_MISSING",
                            Severity = "Error",
                            Message = $"Employee '{empName}' primary bank account must contain an account number or IBAN.",
                            Category = "BankAccount",
                            EmployeeId = employee.Id,
                            EmployeeName = empName
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(bankAccount.BankName)
                        && (!string.IsNullOrWhiteSpace(bankAccount.AccountNumber)
                            || !string.IsNullOrWhiteSpace(bankAccount.IBAN)))
                    {
                        issues.Add(new PayrollValidationIssueDto
                        {
                            Code = "BANK_ACCOUNT_VALID",
                            Severity = "Passed",
                            Message = $"Employee '{empName}' bank account is valid.",
                            Category = "BankAccount",
                            EmployeeId = employee.Id,
                            EmployeeName = empName
                        });
                    }

                    // Bank details copied
                    issues.Add(new PayrollValidationIssueDto
                    {
                        Code = "BANK_ACCOUNT_EXISTS",
                        Severity = "Passed",
                        Message = $"Employee '{empName}' has an active primary bank account.",
                        Category = "BankAccount",
                        EmployeeId = employee.Id,
                        EmployeeName = empName
                    });
                }

                // Salary component check
                if (!employeeWithSalary.Contains(employee.Id))
                {
                    issues.Add(new PayrollValidationIssueDto
                    {
                        Code = "NO_SALARY_COMPONENTS",
                        Severity = "Warning",
                        Message = $"Employee '{empName}' has no active salary components assigned.",
                        Category = "Salary",
                        EmployeeId = employee.Id,
                        EmployeeName = empName
                    });
                }
                else
                {
                    issues.Add(new PayrollValidationIssueDto
                    {
                        Code = "SALARY_COMPONENTS_EXIST",
                        Severity = "Passed",
                        Message = $"Employee '{empName}' has active salary components.",
                        Category = "Salary",
                        EmployeeId = employee.Id,
                        EmployeeName = empName
                    });
                }
            }

            return BuildResult(periodId, periodName, issues);
        }

        public async Task<MyPayslipDto?> GetMyPayslipAsync(
            int employeeId,
            int payrollId,
            CancellationToken cancellationToken)
        {
            var payslip = await _context.Payrolls
                .AsNoTracking()
                .Where(x => x.Id == payrollId
                    && x.EmployeeId == employeeId
                    && x.Status == PayrollStatus.Paid)
                .Select(x => new MyPayslipDto
                {
                    PayrollId = x.Id,

                    EmployeeName = x.Employee.User.FullName,

                    Department = x.Employee.Department.NameEn,

                    Year = x.PayrollPeriod.Year,

                    Month = x.PayrollPeriod.Month,

                    StartDate = x.PayrollPeriod.StartDate,

                    EndDate = x.PayrollPeriod.EndDate,

                    GrossSalary = x.GrossSalary,

                    TotalAllowances = x.TotalAllowances,

                    TotalOvertime = x.TotalOvertime,

                    TotalDeductions = x.TotalDeductions,

                    NetSalary = x.NetSalary,

                    Status = x.Status,

                    ApprovedOn = x.ApprovedOn,

                    PaidOn = x.PaidOn,

                    BankName = x.BankName,

                    BankAccountNumber = x.BankAccountNumber,

                    IBAN = x.IBAN,

                    Items = x.PayrollItems
                        .OrderBy(i =>
                            i.Type == SalaryComponentType.Basic ? 1 :
                            i.Source == PayrollItemSource.Overtime ? 3 :
                            i.Type == SalaryComponentType.Allowance ? 2 :
                            i.Type == SalaryComponentType.Deduction ? 4 :
                            5)
                        .ThenBy(i => i.ItemName)
                        .Select(i => new MicroERP.Application.Features.Payrolls.Reports.DTOs.EmployeePayslipItemDto
                        {
                            Id = i.Id,

                            SalaryComponentId = i.SalaryComponentId,

                            ItemName =
                                i.SalaryComponent != null &&
                                !string.IsNullOrWhiteSpace(i.SalaryComponent.NameEn)
                                    ? i.SalaryComponent.NameEn
                                    : i.ItemName,

                            Description = i.Description,

                            Type = i.Type,

                            Amount = i.Amount,

                            Source = i.Source
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (payslip is null)
                return null;

            payslip.BankAccountNumber =
                SensitiveValueMasker.Mask(payslip.BankAccountNumber);

            payslip.IBAN =
                SensitiveValueMasker.Mask(payslip.IBAN);

            return payslip;
        }

        public async Task<List<MyPayslipListItemDto>> GetMyPayslipsAsync(
            int employeeId,
            CancellationToken cancellationToken)
        {
            return await _context.Payrolls
                .AsNoTracking()
                .Where(x => x.EmployeeId == employeeId
                    && x.Status == PayrollStatus.Paid)
                .OrderByDescending(x => x.PayrollPeriod.Year)
                .ThenByDescending(x => x.PayrollPeriod.Month)
                .Select(x => new MyPayslipListItemDto
                {
                    PayrollId = x.Id,

                    Year = x.PayrollPeriod.Year,

                    Month = x.PayrollPeriod.Month,

                    StartDate = x.PayrollPeriod.StartDate,

                    EndDate = x.PayrollPeriod.EndDate,

                    GrossSalary = x.GrossSalary,

                    NetSalary = x.NetSalary,

                    Status = x.Status,

                    PaidOn = x.PaidOn
                })
                .ToListAsync(cancellationToken);
        }

        private static Result<PayrollValidationResultDto> BuildResult(
            int periodId,
            string periodName,
            List<PayrollValidationIssueDto> issues)
        {
            var errors = issues.Where(i => i.Severity == "Error").ToList();
            var warnings = issues.Where(i => i.Severity == "Warning").ToList();
            var passed = issues.Where(i => i.Severity == "Passed").ToList();

            var result = new PayrollValidationResultDto
            {
                PeriodId = periodId,
                PeriodName = periodName,
                IsValid = errors.Count == 0,
                Errors = errors,
                Warnings = warnings,
                Passed = passed,
                Summary = new PayrollValidationSummaryDto
                {
                    TotalChecked = issues.Count,
                    ErrorCount = errors.Count,
                    WarningCount = warnings.Count,
                    PassedCount = passed.Count
                },
                ValidatedAt = DateTime.UtcNow
            };

            return Result<PayrollValidationResultDto>.Succeeded(result);
        }
    }
}
