using AutoMapper;
using AutoMapper.QueryableExtensions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Common.Utils;
using MicroERP.Application.Features.Payrolls.Reports.DTOs;
using MicroERP.Application.Features.Payrolls.Reports.Interfaces;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Payrolls.Reports.Queries;

public class PayrollReportQueries
    : IPayrollReportQueries
{
    private readonly IApplicationDbContext _context;
    private readonly IMapper _mapper;


    public PayrollReportQueries(
     IApplicationDbContext context,
     IMapper mapper)
    {
        _context = context;
        _mapper = mapper;
    }




    public async Task<Result<PayrollSummaryReportDto>> GetPayrollSummaryAsync(
    PayrollSummaryFilterDto filter,
    CancellationToken cancellationToken = default)
{
    var period = await _context.PayrollPeriods
        .AsNoTracking()
        .Where(x => x.Id == filter.PayrollPeriodId)
        .Select(x => new
        {
            x.Id,
            x.Year,
            x.Month
        })
        .FirstOrDefaultAsync(cancellationToken);

    if (period == null)
    {
        return Result<PayrollSummaryReportDto>.Failure(
            "Payroll period was not found.");
    }

    var query = _context.Payrolls
        .AsNoTracking()
        .Where(x => x.PayrollPeriodId == filter.PayrollPeriodId);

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

    var payrolls = await query
        .Select(x => new PayrollSummaryDto
        {
            PayrollId = x.Id,
            EmployeeId = x.EmployeeId,
            EmployeeName = x.Employee.User.FullName,
            Department = x.Employee.Department.NameEn,
            GrossSalary = x.GrossSalary,
            TotalAllowances = x.TotalAllowances,
            TotalOvertime = x.TotalOvertime,
            TotalDeductions = x.TotalDeductions,
            NetSalary = x.NetSalary,
            Status = x.Status
        })
        .OrderBy(x => x.Department)
        .ThenBy(x => x.EmployeeName)
        .ToListAsync(cancellationToken);

    // An existing period with zero payroll rows is a normal empty-data
    // state (D2): fall through to the zero-valued result instead of failing.
    var result = new PayrollSummaryReportDto
    {
        Year = period.Year,
        Month = period.Month,
        Payrolls = payrolls,
        EmployeesCount = payrolls
            .Select(x => x.EmployeeId)
            .Distinct()
            .Count(),
        TotalGrossSalary = payrolls.Sum(x => x.GrossSalary),
        TotalAllowances = payrolls.Sum(x => x.TotalAllowances),
        TotalOvertime = payrolls.Sum(x => x.TotalOvertime),
        TotalDeductions = payrolls.Sum(x => x.TotalDeductions),
        TotalNetSalary = payrolls.Sum(x => x.NetSalary)
    };

    return Result<PayrollSummaryReportDto>.Succeeded(result);
}


    public async Task<Result<List<PayrollTrendDto>>> GetPayrollTrendAsync(
    PayrollTrendFilterDto filter,
    CancellationToken cancellationToken = default)
{
    var query = _context.Payrolls
        .AsNoTracking()
        .Where(x => x.PayrollPeriod.Year == filter.Year);

    if (filter.DepartmentId.HasValue)
    {
        query = query.Where(x =>
            x.Employee.DepartmentId == filter.DepartmentId.Value);
    }

    var result = await query
        .GroupBy(x => new
        {
            x.PayrollPeriodId,
            x.PayrollPeriod.Year,
            x.PayrollPeriod.Month
        })
        .OrderBy(g => g.Key.Year)
        .ThenBy(g => g.Key.Month)
        .Select(g => new PayrollTrendDto
        {
            PayrollPeriodId = g.Key.PayrollPeriodId,

            Period = $"{g.Key.Month:00}/{g.Key.Year}",

            TotalGrossSalary = g.Sum(x => x.GrossSalary),

            TotalNetSalary = g.Sum(x => x.NetSalary),

            TotalDeductions = g.Sum(x => x.TotalDeductions),

            TotalOvertime = g.Sum(x => x.TotalOvertime)
        })
        .ToListAsync(cancellationToken);

    // A valid year with no payroll rows is a normal empty-data state (D2):
    // return a successful empty trend result instead of failing.
    return Result<List<PayrollTrendDto>>.Succeeded(result);
}



    public async Task<Result<PayrollDetailsDto>>
     GetPayrollDetailsAsync(
         PayrollDetailsFilterDto filter,
         CancellationToken cancellationToken = default,
         bool includeBankDetails = false)
    {
        var payroll =
            await _context.Payrolls
                .AsNoTracking()
                .Include(x => x.Employee)
                    .ThenInclude(x => x.User)
                .Include(x => x.Employee.Department)
                .Include(x => x.PayrollPeriod)
                .Include(x => x.ApprovedByUser)
                .Include(x => x.PaidByUser)
                .Include(x => x.PayrollItems)
                    .ThenInclude(x => x.SalaryComponent)
                .FirstOrDefaultAsync(
                    x => x.Id == filter.PayrollId,
                    cancellationToken);

        if (payroll == null)
        {
            return Result<PayrollDetailsDto>
                .Failure(
                    "Payroll not found.");
        }

        var result =
            new PayrollDetailsDto
            {
                PayrollId =
                    payroll.Id,

                EmployeeId =
                    payroll.EmployeeId,

                EmployeeName =
                    payroll.Employee.User.FullName,

                Department =
                    payroll.Employee.Department.NameEn,

                Period =
                    $"{payroll.PayrollPeriod.Month}/{payroll.PayrollPeriod.Year}",

                Status =
                    payroll.Status,

                GrossSalary =
                    payroll.GrossSalary,

                TotalAllowances =
                    payroll.TotalAllowances,

                TotalOvertime =
                    payroll.TotalOvertime,

                TotalDeductions =
                    payroll.TotalDeductions,

                NetSalary =
                    payroll.NetSalary,

                ApprovedOn =
                    payroll.ApprovedOn,

                ApprovedByUserName =
                    payroll.ApprovedByUser?.FullName,

                PaidOn =
                    payroll.PaidOn,

                PaidByUserName =
                    payroll.PaidByUser?.FullName,

                BankName =
                    payroll.BankName,

                BankAccountNumber =
                    payroll.BankAccountNumber,

                IBAN =
                    payroll.IBAN,

                Items =
          payroll.PayrollItems?
        .Where(x => x.SalaryComponent != null)
        .OrderBy(x =>
            x.SalaryComponent!.Type)
        .ThenBy(x =>
            x.SalaryComponent!.NameEn)
        .Select(x =>
            new PayrollItemDetailsDto
            {
                SalaryComponentId =
                    x.SalaryComponentId ?? 0,

                ComponentName =
                    x.SalaryComponent!.NameEn,

                Type =
                    x.SalaryComponent.Type,

                Amount =
                    x.Amount
            })
        .ToList()
    ?? []
            };

        if (!includeBankDetails)
        {
            result.BankAccountNumber =
                SensitiveValueMasker.Mask(
                    result.BankAccountNumber);

            result.IBAN =
                SensitiveValueMasker.Mask(
                    result.IBAN);
        }

        return Result<PayrollDetailsDto>
            .Succeeded(result);
    }



    public async Task<Result<EmployeePayrollHistoryResultDto>>
     GetEmployeePayrollHistoryAsync(
         EmployeePayrollHistoryFilterDto filter,
         CancellationToken cancellationToken = default)
    {
        var employeeExists =
            await _context.Employees
                .AnyAsync(
                    x => x.Id == filter.EmployeeId,
                    cancellationToken);

        if (!employeeExists)
        {
            return Result<EmployeePayrollHistoryResultDto>
                .Failure(
                    "Employee not found.");
        }

        var payrolls =
            await _context.Payrolls
                .AsNoTracking()
                .Where(x =>
                    x.EmployeeId ==
                    filter.EmployeeId)
                .OrderByDescending(
                    x => x.PayrollPeriod.Year)
                .ThenByDescending(
                    x => x.PayrollPeriod.Month)
                .Select(x =>
                    new EmployeePayrollHistoryDto
                    {
                        PayrollId =
                            x.Id,

                        PayrollPeriodId =
                            x.PayrollPeriodId,

                        EmployeeId =
                            x.EmployeeId,

                        EmployeeName =
                            x.Employee.User.FullName,

                        Department =
                            x.Employee.Department.NameEn,

                        PositionNameAr =
                            x.Employee.Position != null
                                ? x.Employee.Position.NameAr
                                : null,

                        PositionNameEn =
                            x.Employee.Position != null
                                ? x.Employee.Position.NameEn
                                : null,

                        HireDate =
                            x.Employee.HireDate,

                        Year =
                            x.PayrollPeriod.Year,

                        Month =
                            x.PayrollPeriod.Month,

                        PeriodName =
                            $"{x.PayrollPeriod.Month}/{x.PayrollPeriod.Year}",

                        GrossSalary =
                            x.GrossSalary,

                        TotalAllowances =
                            x.TotalAllowances,

                        TotalOvertime =
                            x.TotalOvertime,

                        TotalDeductions =
                            x.TotalDeductions,

                        NetSalary =
                            x.NetSalary,

                        Status =
                            x.Status,

                        CreatedOn =
                            x.CreatedOn
                    })
                .ToListAsync(
                    cancellationToken);

        var totals =
            new EmployeePayrollHistoryTotalsDto
            {
                GrossSalary =
                    payrolls.Sum(x => x.GrossSalary),

                TotalAllowances =
                    payrolls.Sum(x => x.TotalAllowances),

                TotalOvertime =
                    payrolls.Sum(x => x.TotalOvertime),

                TotalDeductions =
                    payrolls.Sum(x => x.TotalDeductions),

                NetSalary =
                    payrolls.Sum(x => x.NetSalary)
            };

        return Result<EmployeePayrollHistoryResultDto>
            .Succeeded(
                new EmployeePayrollHistoryResultDto
                {
                    Items = payrolls,
                    Totals = totals
                });
    }


    public async Task<Result<PayrollStatisticsDto>> GetPayrollStatisticsAsync(
      PayrollStatisticsFilterDto filter,
      CancellationToken cancellationToken = default)
    {
        var period =
            await _context.PayrollPeriods
                .AsNoTracking()
                .Where(x => x.Id == filter.PayrollPeriodId)
                .Select(x => new
                {
                    x.Id,
                    x.Year,
                    x.Month
                })
                .FirstOrDefaultAsync(cancellationToken);

        if (period == null)
        {
            return Result<PayrollStatisticsDto>
                .Failure("Payroll period not found.");
        }

        var query =
            _context.Payrolls
                .AsNoTracking()
                .Where(x =>
                    x.PayrollPeriodId ==
                    filter.PayrollPeriodId);

        if (filter.DepartmentId.HasValue)
        {
            query = query.Where(x =>
                x.Employee.DepartmentId ==
                filter.DepartmentId.Value);
        }

        var payrolls =
            await query
                .ToListAsync(cancellationToken);

        if (payrolls.Count == 0)
        {
            // An existing period with zero payroll rows is a normal
            // empty-data state (D2). Average/Max/Min would throw on an
            // empty sequence, so the zero-valued payload is built here.
            return Result<PayrollStatisticsDto>.Succeeded(
                new PayrollStatisticsDto
                {
                    PayrollPeriodId = period.Id,
                    Period = $"{period.Month:00}/{period.Year}",
                    EmployeesCount = 0,
                    DraftEmployeesCount = 0,
                    CalculatedEmployeesCount = 0,
                    ApprovedEmployeesCount = 0,
                    PaidEmployeesCount = 0,
                    TotalGrossSalary = 0m,
                    TotalAllowances = 0m,
                    TotalOvertime = 0m,
                    TotalDeductions = 0m,
                    TotalNetSalary = 0m,
                    AverageNetSalary = 0m,
                    HighestNetSalary = 0m,
                    LowestNetSalary = 0m,
                });
        }

        var overtimeQuery =
            _context.PayrollItems
                .AsNoTracking()
                .Where(x =>
                    x.Payroll.PayrollPeriodId ==
                    filter.PayrollPeriodId &&
                    x.Source ==
                    PayrollItemSource.Overtime);

        if (filter.DepartmentId.HasValue)
        {
            overtimeQuery =
                overtimeQuery.Where(x =>
                    x.Payroll.Employee.DepartmentId ==
                    filter.DepartmentId.Value);
        }


        var result =
            new PayrollStatisticsDto
            {
                PayrollPeriodId =
                    period.Id,

                Period =
                    $"{period.Month:00}/{period.Year}",

                EmployeesCount =
                    payrolls.Count,

                DraftEmployeesCount =
                    payrolls.Count(x =>
                        x.Status ==
                        PayrollStatus.Draft),

                CalculatedEmployeesCount =
                    payrolls.Count(x =>
                        x.Status ==
                        PayrollStatus.Calculated),

                ApprovedEmployeesCount =
                    payrolls.Count(x =>
                        x.Status ==
                        PayrollStatus.Approved),

                PaidEmployeesCount =
                    payrolls.Count(x =>
                        x.Status ==
                        PayrollStatus.Paid),

                TotalGrossSalary =
                    payrolls.Sum(x =>
                        x.GrossSalary),

                TotalAllowances =
                    payrolls.Sum(x =>
                        x.TotalAllowances),

                TotalOvertime =
                 payrolls.Sum(x =>
                     x.TotalOvertime),

                TotalDeductions =
                    payrolls.Sum(x =>
                        x.TotalDeductions),

                TotalNetSalary =
                    payrolls.Sum(x =>
                        x.NetSalary),

                AverageNetSalary =
                    payrolls.Average(x =>
                        x.NetSalary),

                HighestNetSalary =
                    payrolls.Max(x =>
                        x.NetSalary),

                LowestNetSalary =
                    payrolls.Min(x =>
                        x.NetSalary)
            };

        return Result<PayrollStatisticsDto>
            .Succeeded(result);
    }

    public async Task<Result<List<SalaryComponentReportDto>>>
    GetSalaryComponentReportAsync(
    SalaryComponentReportFilterDto filter,
    CancellationToken cancellationToken = default)
    {
        var periodExists =
            await _context.PayrollPeriods
            .AnyAsync(
                x => x.Id == filter.PayrollPeriodId,
                cancellationToken);


        if (!periodExists)
        {
            return Result<List<SalaryComponentReportDto>>
                .Failure("Payroll period not found.");
        }



        var result =
    await _context.PayrollItems
        .AsNoTracking()
        .Where(x =>
            x.Payroll.PayrollPeriodId ==
                filter.PayrollPeriodId &&
            x.SalaryComponent != null)
        .GroupBy(x => new
        {
            x.SalaryComponentId,
            x.SalaryComponent!.NameAr,
            x.SalaryComponent.Type
        })
            .Select(x => new SalaryComponentReportDto
            {
                SalaryComponentId =
                    x.Key.SalaryComponentId ?? 0,

                ComponentName =
                    x.Key.NameAr,

                Type =
                    x.Key.Type,

                EmployeesCount =
                    x.Count(),

                TotalAmount =
                    x.Sum(i => i.Amount)
            })
            .OrderBy(x => x.Type)
            .ThenBy(x => x.ComponentName)
            .ToListAsync(cancellationToken);



        return Result<List<SalaryComponentReportDto>>
            .Succeeded(result);
    }

    public async Task<Result<List<AdjustmentReportDto>>>
    GetAdjustmentReportAsync(
    AdjustmentReportFilterDto filter,
    CancellationToken cancellationToken = default)
    {
        var periodExists =
            await _context.PayrollPeriods
            .AsNoTracking()
            .AnyAsync(
                x => x.Id == filter.PayrollPeriodId,
                cancellationToken);


        if (!periodExists)
        {
            return Result<List<AdjustmentReportDto>>
                .Failure(
                    "Payroll period not found.");
        }


        var query =
            _context.PayrollAdjustments
            .AsNoTracking()
            .Where(x =>
                x.PayrollPeriodId ==
                filter.PayrollPeriodId);


        if (filter.EmployeeId.HasValue)
        {
            query =
                query.Where(x =>
                    x.EmployeeId ==
                    filter.EmployeeId.Value);
        }


        if (filter.Type.HasValue)
        {
            query =
                query.Where(x =>
                    x.Type ==
                    filter.Type.Value);
        }


        if (filter.IsApplied.HasValue)
        {
            query =
                query.Where(x =>
                    x.IsApplied ==
                    filter.IsApplied.Value);
        }


        var result =
      await query
          .Select(x => new AdjustmentReportDto
          {
              Id = x.Id,

              EmployeeId = x.EmployeeId,

              EmployeeName =
                  x.Employee.User.FullName,

              Department =
                  x.Employee.Department.NameAr,

              SalaryComponentId =
                  x.SalaryComponentId,

              SalaryComponentName =
                  x.SalaryComponent != null
                      ? x.SalaryComponent.NameAr
                      : null,

              Type = x.Type,

              Title = x.Title,

              Amount = x.Amount,

              Notes = x.Notes,

              IsApplied = x.IsApplied,

              // Payroll Period
              Year =
                  x.PayrollPeriod.Year,

              Month =
                  x.PayrollPeriod.Month
          })
          .OrderBy(x => x.EmployeeName)
          .ThenBy(x => x.Id)
          .ToListAsync(cancellationToken);


        // D2 (empty payroll data contract): an existing period with no
        // matching adjustment rows is a normal empty-data state, not a
        // failure. A nonexistent period is still a Failure above.
        return Result<List<AdjustmentReportDto>>
            .Succeeded(result);
    }


    public async Task<Result<List<AttendanceDeductionReportDto>>>
    GetAttendanceDeductionReportAsync(
    AttendanceDeductionReportFilterDto filter,
    CancellationToken cancellationToken = default)
    {
        var period =
            await _context.PayrollPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == filter.PayrollPeriodId,
                cancellationToken);


        if (period == null)
        {
            return Result<List<AttendanceDeductionReportDto>>
                .Failure(
                    "Payroll period not found.");
        }



        // Authoritative row source: persisted attendance-source payroll
        // items for the selected period. An employee appears in the
        // report only when matching deduction items exist (Amount > 0).
        var deductionItemsQuery =
            _context.PayrollItems
            .AsNoTracking()
            .Where(x =>
                x.Payroll.PayrollPeriodId ==
                filter.PayrollPeriodId &&
                x.Source ==
                PayrollItemSource.Attendance &&
                x.Type ==
                SalaryComponentType.Deduction &&
                x.Amount > 0);



        if (filter.EmployeeId.HasValue)
        {
            deductionItemsQuery =
                deductionItemsQuery.Where(x =>
                    x.Payroll.EmployeeId ==
                    filter.EmployeeId.Value);
        }



        if (filter.DepartmentId.HasValue)
        {
            deductionItemsQuery =
                deductionItemsQuery.Where(x =>
                    x.Payroll.Employee.DepartmentId ==
                    filter.DepartmentId.Value);
        }



        var deductionRows =
            await deductionItemsQuery
            .GroupBy(x => new
            {
                x.Payroll.EmployeeId,

                EmployeeName =
                    x.Payroll.Employee.User.FullName,

                Department =
                    x.Payroll.Employee.Department.NameAr
            })
            .Select(x => new
            {
                x.Key.EmployeeId,

                x.Key.EmployeeName,

                x.Key.Department,

                // Persisted amounts only: no recalculation.
                DeductionAmount =
                    x.Sum(i =>
                        i.Amount)
            })
            .ToListAsync(cancellationToken);



        // Attendance minutes enrichment only: never determines row
        // inclusion and never changes persisted amounts.
        var employeeIds =
            deductionRows
            .Select(x =>
                x.EmployeeId)
            .ToList();



        var attendanceData =
            await _context.AttendanceRecords
            .AsNoTracking()
            .Where(x =>
                employeeIds.Contains(x.EmployeeId) &&
                x.Date >= period.StartDate &&
                x.Date <= period.EndDate)
            .GroupBy(x =>
                x.EmployeeId)
            .Select(x => new
            {
                EmployeeId =
                    x.Key,


                AbsentDays =
                    x.Count(r =>
                        r.Status ==
                        AttendanceStatus.Absent),


                LateMinutes =
                    x.Sum(r =>
                        r.LateMinutes),


                EarlyLeaveMinutes =
                    x.Sum(r =>
                        r.EarlyLeaveMinutes),


                LostTimeMinutes =
                    x.Sum(r =>
                        r.LostTimeMinutes)
            })
            .ToListAsync(cancellationToken);



        var result =
            deductionRows
            .Select(x =>
            {
                var attendance =
                    attendanceData
                    .FirstOrDefault(a =>
                        a.EmployeeId ==
                        x.EmployeeId);

                return new AttendanceDeductionReportDto
                {
                    EmployeeId =
                        x.EmployeeId,

                    EmployeeName =
                        x.EmployeeName,

                    Department =
                        x.Department,


                    AbsentDays =
                        attendance?.AbsentDays ?? 0,


                    LateMinutes =
                        attendance?.LateMinutes ?? 0,


                    EarlyLeaveMinutes =
                        attendance?.EarlyLeaveMinutes ?? 0,


                    LostTimeMinutes =
                        attendance?.LostTimeMinutes ?? 0,


                    DeductionAmount =
                        x.DeductionAmount
                };
            })
            .OrderBy(x =>
                x.EmployeeName)
            .ThenBy(x =>
                x.EmployeeId)
            .ToList();



        return Result<List<AttendanceDeductionReportDto>>
            .Succeeded(result);
    }

    public async Task<Result<BankTransferReportDto>>
     GetBankTransferReportAsync(
     BankTransferReportFilterDto filter,
     CancellationToken cancellationToken = default,
     bool includeBankDetails = false)
    {
        var period =
            await _context.PayrollPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == filter.PayrollPeriodId,
                cancellationToken);


        if (period == null)
        {
            return Result<BankTransferReportDto>
                .Failure(
                    "Payroll period not found.");
        }


        var query =
            _context.Payrolls
            .AsNoTracking()
            .Where(x =>
                x.PayrollPeriodId ==
                filter.PayrollPeriodId);


        if (filter.DepartmentId.HasValue)
        {
            query =
                query.Where(x =>
                    x.Employee.DepartmentId ==
                    filter.DepartmentId.Value);
        }


        if (filter.Status.HasValue)
        {
            query =
                query.Where(x =>
                    x.Status ==
                    filter.Status.Value);
        }


        var employees =
            await query
            .Select(x => new BankTransferEmployeeDto
            {
                PayrollId =
                    x.Id,


                EmployeeId =
                    x.EmployeeId,


                EmployeeName =
                    x.Employee.User.FullName,


                BankName =
                    x.BankName,


                AccountNumber =
                    x.BankAccountNumber,


                IBAN =
                    x.IBAN,


                Amount =
                    x.NetSalary,


                Status =
                    x.Status
            })
            .OrderBy(x =>
                x.EmployeeName)
            .ToListAsync(
                cancellationToken);


        if (!includeBankDetails)
        {
            foreach (var employee in employees)
            {
                employee.AccountNumber =
                    SensitiveValueMasker.Mask(
                        employee.AccountNumber);

                employee.IBAN =
                    SensitiveValueMasker.Mask(
                        employee.IBAN);
            }
        }


        // D2 (empty payroll data contract): an existing period with no
        // payroll rows is a normal empty-data state, not a failure. A
        // nonexistent period is still a Failure above.
        var result =
            new BankTransferReportDto
            {
                PayrollPeriodId =
                    period.Id,


                Period =
                    $"{period.Month}/{period.Year}",


                EmployeesCount =
                    employees.Count,


                TotalTransferAmount =
                    employees.Sum(x =>
                        x.Amount),


                Employees =
                    employees
            };


        return Result<BankTransferReportDto>
            .Succeeded(result);
    }

    public async Task<Result<EmployeePayslipDto>> GetEmployeePayslipAsync(
        int payrollId,
        CancellationToken cancellationToken = default,
        bool includeBankDetails = false)
    {
        var payslip =
            await _context.Payrolls
                .AsNoTracking()
                .Where(x => x.Id == payrollId)
                .Select(x => new EmployeePayslipDto
                {
                    PayrollId = x.Id,

                    EmployeeId = x.EmployeeId,

                    EmployeeName =
                        x.Employee.User.FullName,

                    Department =
                        x.Employee.Department.NameEn,

                    Year =
                        x.PayrollPeriod.Year,

                    Month =
                        x.PayrollPeriod.Month,

                    StartDate =
                        x.PayrollPeriod.StartDate,

                    EndDate =
                        x.PayrollPeriod.EndDate,

                    GrossSalary =
                        x.GrossSalary,

                    TotalAllowances =
                        x.TotalAllowances,

                    TotalOvertime =
                        x.TotalOvertime,

                    TotalDeductions =
                        x.TotalDeductions,

                    NetSalary =
                        x.NetSalary,

                    Status =
                        x.Status,

                    ApprovedOn =
                        x.ApprovedOn,

                    PaidOn =
                        x.PaidOn,

                    BankName =
                        x.BankName,

                    BankAccountNumber =
                        x.BankAccountNumber,

                    IBAN =
                        x.IBAN,

                    Items =
               x.PayrollItems
                .OrderBy(i =>
                    i.Type == SalaryComponentType.Basic ? 1 :
                    i.Source == PayrollItemSource.Overtime ? 3 :
                    i.Type == SalaryComponentType.Allowance ? 2 :
                    i.Type == SalaryComponentType.Deduction ? 4 :
                    5)
                .ThenBy(i => i.ItemName)
                .Select(i => new EmployeePayslipItemDto
                {
                    Id = i.Id,
              
                    SalaryComponentId =
                        i.SalaryComponentId,

                   ItemName =
                   i.SalaryComponent != null &&
                   !string.IsNullOrWhiteSpace(i.SalaryComponent.NameEn)
                       ? i.SalaryComponent.NameEn
                       : i.ItemName,
                  
                    Description =
                        i.Description,
              
                    Type =
                        i.Type,
              
                    Amount =
                        i.Amount,
              
                    Source =
                        i.Source
                })
                .ToList()
                })
                .FirstOrDefaultAsync(cancellationToken);

        if (payslip == null)
        {
            return Result<EmployeePayslipDto>.Failure(
                "Payroll was not found.");
        }

        if (!includeBankDetails)
        {
            payslip.BankAccountNumber =
                SensitiveValueMasker.Mask(
                    payslip.BankAccountNumber);

            payslip.IBAN =
                SensitiveValueMasker.Mask(
                    payslip.IBAN);
        }

        return Result<EmployeePayslipDto>.Succeeded(
            payslip);
    }


    public async Task<Result<PayrollReconciliationResultDto>>
    GetPayrollReconciliationAsync(
    PayrollReconciliationFilterDto filter,
    CancellationToken cancellationToken = default)
    {
        var period =
            await _context.PayrollPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == filter.PayrollPeriodId,
                cancellationToken);

        if (period == null)
        {
            return Result<PayrollReconciliationResultDto>
                .Failure(
                    "Payroll period not found.");
        }

        // ── Active employees in scope ──────────────────────
        var activeEmployeesQuery =
            _context.Employees
            .AsNoTracking()
            .Where(x =>
                x.Status ==
                Domin.Enums.EmployeeStatus.Active);

        if (filter.DepartmentId.HasValue)
        {
            activeEmployeesQuery =
                activeEmployeesQuery.Where(x =>
                    x.DepartmentId ==
                    filter.DepartmentId.Value);
        }

        var activeEmployeeIds =
            await activeEmployeesQuery
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        // ── Payrolls for this period ───────────────────────
        var payrollQuery =
            _context.Payrolls
            .AsNoTracking()
            .Where(x =>
                x.PayrollPeriodId ==
                filter.PayrollPeriodId);

        if (filter.DepartmentId.HasValue)
        {
            payrollQuery =
                payrollQuery.Where(x =>
                    x.Employee.DepartmentId ==
                    filter.DepartmentId.Value);
        }

        var payrolls =
            await payrollQuery
            .Select(x => new
            {
                x.Id,
                x.EmployeeId,
                EmployeeName =
                    x.Employee.User.FullName,
                Department =
                    x.Employee.Department.NameEn,
                x.GrossSalary,
                x.TotalAllowances,
                x.TotalOvertime,
                x.TotalDeductions,
                x.NetSalary,
                x.Status,
                x.BankName,
                x.BankAccountNumber,
                x.IBAN,
            })
            .OrderBy(x => x.Department)
            .ThenBy(x => x.EmployeeName)
            .ToListAsync(cancellationToken);

        // ── Payroll items grouped by payroll ───────────────
        var payrollIds = payrolls.Select(x => x.Id).ToList();

        var itemsByPayroll =
            await _context.PayrollItems
            .AsNoTracking()
            .Where(x =>
                payrollIds.Contains(x.PayrollId))
            .GroupBy(x => new
            {
                x.PayrollId,
                x.Type,
                x.Source,
            })
            .Select(x => new
            {
                x.Key.PayrollId,
                x.Key.Type,
                x.Key.Source,
                TotalAmount =
                    x.Sum(i => i.Amount),
                Count = x.Count(),
            })
            .ToListAsync(cancellationToken);

        // ── Adjustments for this period ────────────────────
        var adjustmentsQuery =
            _context.PayrollAdjustments
            .AsNoTracking()
            .Where(x =>
                x.PayrollPeriodId ==
                filter.PayrollPeriodId);

        if (filter.DepartmentId.HasValue)
        {
            adjustmentsQuery =
                adjustmentsQuery.Where(x =>
                    x.Employee.DepartmentId ==
                    filter.DepartmentId.Value);
        }

        var adjustments =
            await adjustmentsQuery
            .Select(x => new
            {
                x.Id,
                x.EmployeeId,
                x.Type,
                x.Title,
                x.Amount,
                x.IsApplied,
            })
            .ToListAsync(cancellationToken);

        // ── Loans with pending installments in this period ─
        var loanInstallments =
            await _context.EmployeeLoanInstallments
            .AsNoTracking()
            .Where(x =>
                x.DueDate >= period.StartDate &&
                x.DueDate <= period.EndDate &&
                x.Status ==
                    LoanInstallmentStatus.Pending)
            .Select(x => new
            {
                x.Id,
                LoanId =
                    x.EmployeeLoan.Id,
                LoanTitle =
                    x.EmployeeLoan.Title,
                EmployeeId =
                    x.EmployeeLoan.EmployeeId,
                x.InstallmentNumber,
                x.Amount,
                x.Status,
            })
            .ToListAsync(cancellationToken);

        // ── Attendance deduction items ─────────────────────
        var attendanceItems =
            await _context.PayrollItems
            .AsNoTracking()
            .Where(x =>
                x.Payroll.PayrollPeriodId ==
                filter.PayrollPeriodId &&
                x.Source ==
                    PayrollItemSource.Attendance)
            .GroupBy(x =>
                x.Payroll.EmployeeId)
            .Select(x => new
            {
                EmployeeId = x.Key,
                TotalAmount =
                    x.Sum(i => i.Amount),
                Count = x.Count(),
            })
            .ToListAsync(cancellationToken);

        // ── Duplicate detection ────────────────────────────
        var duplicateGroups =
            payrolls
            .GroupBy(x => x.EmployeeId)
            .Where(x => x.Count() > 1)
            .Select(x => new
            {
                EmployeeId = x.Key,
                Count = x.Count(),
                Names =
                    x.Select(p => p.EmployeeName)
                     .First(),
            })
            .ToList();

        var duplicateEmployeeIds =
            duplicateGroups
            .Select(x => x.EmployeeId)
            .ToHashSet();

        // ── Missing records ────────────────────────────────
        var payrollEmployeeIds =
            payrolls
            .Select(x => x.EmployeeId)
            .ToHashSet();

        var missingEmployeeIds =
            activeEmployeeIds
            .Where(id =>
                !payrollEmployeeIds.Contains(id))
            .ToList();

        // Fetch missing employee names
        var missingEmployees =
            missingEmployeeIds.Any()
                ? await _context.Employees
                    .AsNoTracking()
                    .Where(x =>
                        missingEmployeeIds
                            .Contains(x.Id))
                    .Select(x => new
                    {
                        x.Id,
                        Name =
                            x.User.FullName,
                        Department =
                            x.Department.NameEn,
                    })
                    .ToListAsync(cancellationToken)
                : [];

        // ── Build reconciliation items ─────────────────────
        var allIssues =
            new List<ReconciliationIssueDto>();

        var employeeItems =
            new List<PayrollReconciliationItemDto>();

        foreach (var payroll in payrolls)
        {
            var employeeIssues =
                new List<ReconciliationIssueDto>();

            var payrollItems =
                itemsByPayroll
                .Where(x =>
                    x.PayrollId ==
                    payroll.Id)
                .ToList();

            // ── Arithmetic check ──
            var expectedNet =
                payroll.GrossSalary +
                payroll.TotalOvertime -
                payroll.TotalDeductions;

            var arithmeticDiff =
                Math.Abs(
                    expectedNet -
                    payroll.NetSalary);

            var arithmeticMatch =
                arithmeticDiff < 0.01m;

            var arithmeticCheck =
                new PayrollArithmeticCheckDto
                {
                    PersistedGrossSalary =
                        payroll.GrossSalary,
                    PersistedTotalOvertime =
                        payroll.TotalOvertime,
                    PersistedTotalDeductions =
                        payroll.TotalDeductions,
                    PersistedNetSalary =
                        payroll.NetSalary,
                    ExpectedNetSalary =
                        expectedNet,
                    Difference =
                        arithmeticDiff,
                    IsMatch =
                        arithmeticMatch,
                };

            if (!arithmeticMatch)
            {
                employeeIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "ARITH_NET_MISMATCH",
                        Severity = "Error",
                        Category =
                            "PayrollArithmetic",
                        Message =
                            $"Net salary mismatch: expected {expectedNet:N2}, found {payroll.NetSalary:N2}, difference {arithmeticDiff:N2}.",
                        EmployeeId =
                            payroll.EmployeeId,
                        EmployeeName =
                            payroll.EmployeeName,
                        PayrollId =
                            payroll.Id,
                    });
            }

            // ── Item checks ──
            var allowanceItems =
                payrollItems
                .Where(x =>
                    x.Type ==
                        SalaryComponentType.Allowance &&
                    x.Source !=
                        PayrollItemSource.Overtime)
                .Sum(x =>
                    x.TotalAmount);

            var deductionItems =
                payrollItems
                .Where(x =>
                    x.Type ==
                        SalaryComponentType.Deduction)
                .Sum(x =>
                    x.TotalAmount);

            var overtimeItems =
                payrollItems
                .Where(x =>
                    x.Source ==
                        PayrollItemSource.Overtime)
                .Sum(x =>
                    x.TotalAmount);

            var allowanceDiff =
                Math.Abs(
                    allowanceItems -
                    payroll.TotalAllowances);

            var deductionDiff =
                Math.Abs(
                    deductionItems -
                    payroll.TotalDeductions);

            var overtimeDiff =
                Math.Abs(
                    overtimeItems -
                    payroll.TotalOvertime);

            var itemCheck =
                new PayrollItemCheckDto
                {
                    SumOfAllowanceItems =
                        allowanceItems,
                    PersistedTotalAllowances =
                        payroll.TotalAllowances,
                    AllowanceDifference =
                        allowanceDiff,
                    SumOfDeductionItems =
                        deductionItems,
                    PersistedTotalDeductions =
                        payroll.TotalDeductions,
                    DeductionDifference =
                        deductionDiff,
                    SumOfOvertimeItems =
                        overtimeItems,
                    PersistedTotalOvertime =
                        payroll.TotalOvertime,
                    OvertimeDifference =
                        overtimeDiff,
                    AllowancesMatch =
                        allowanceDiff < 0.01m,
                    DeductionsMatch =
                        deductionDiff < 0.01m,
                    OvertimeMatch =
                        overtimeDiff < 0.01m,
                };

            if (!itemCheck.AllowancesMatch)
            {
                employeeIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "ITEM_ALLOWANCE_MISMATCH",
                        Severity = "Error",
                        Category =
                            "PayrollItems",
                        Message =
                            $"Allowance items total {allowanceItems:N2} does not match persisted TotalAllowances {payroll.TotalAllowances:N2}, difference {allowanceDiff:N2}.",
                        EmployeeId =
                            payroll.EmployeeId,
                        EmployeeName =
                            payroll.EmployeeName,
                        PayrollId =
                            payroll.Id,
                    });
            }

            if (!itemCheck.DeductionsMatch)
            {
                employeeIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "ITEM_DEDUCTION_MISMATCH",
                        Severity = "Error",
                        Category =
                            "PayrollItems",
                        Message =
                            $"Deduction items total {deductionItems:N2} does not match persisted TotalDeductions {payroll.TotalDeductions:N2}, difference {deductionDiff:N2}.",
                        EmployeeId =
                            payroll.EmployeeId,
                        EmployeeName =
                            payroll.EmployeeName,
                        PayrollId =
                            payroll.Id,
                    });
            }

            if (!itemCheck.OvertimeMatch)
            {
                employeeIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "ITEM_OVERTIME_MISMATCH",
                        Severity = "Error",
                        Category =
                            "PayrollItems",
                        Message =
                            $"Overtime items total {overtimeItems:N2} does not match persisted TotalOvertime {payroll.TotalOvertime:N2}, difference {overtimeDiff:N2}.",
                        EmployeeId =
                            payroll.EmployeeId,
                        EmployeeName =
                            payroll.EmployeeName,
                        PayrollId =
                            payroll.Id,
                    });
            }

            // ── Bank transfer check ──
            var hasBank =
                !string.IsNullOrWhiteSpace(
                    payroll.BankName) &&
                (!string.IsNullOrWhiteSpace(
                    payroll.BankAccountNumber) ||
                 !string.IsNullOrWhiteSpace(
                    payroll.IBAN));

            var bankCheck =
                new BankTransferCheckDto
                {
                    PersistedNetSalary =
                        payroll.NetSalary,
                    TransferAmount =
                        payroll.NetSalary,
                    Difference = 0,
                    IsMatch = true,
                    HasBankAccount = hasBank,
                };

            if (!hasBank)
            {
                employeeIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "BANK_NO_ACCOUNT",
                        Severity = "Warning",
                        Category =
                            "BankTransfer",
                        Message =
                            "No bank account configured for this employee. Bank transfer cannot be processed.",
                        EmployeeId =
                            payroll.EmployeeId,
                        EmployeeName =
                            payroll.EmployeeName,
                        PayrollId =
                            payroll.Id,
                    });
            }

            // ── Adjustment check ──
            var employeeAdjustments =
                adjustments
                .Where(x =>
                    x.EmployeeId ==
                    payroll.EmployeeId)
                .ToList();

            var appliedAdj =
                employeeAdjustments
                .Where(x =>
                    x.IsApplied)
                .ToList();

            var unappliedAdj =
                employeeAdjustments
                .Where(x =>
                    !x.IsApplied)
                .ToList();

            var adjustmentCheck =
                new AdjustmentCheckDto
                {
                    TotalAdjustments =
                        employeeAdjustments.Count,
                    AppliedAdjustments =
                        appliedAdj.Count,
                    UnappliedAdjustments =
                        unappliedAdj.Count,
                    TotalAdjustmentAmount =
                        employeeAdjustments
                            .Sum(x => x.Amount),
                    AppliedAdjustmentAmount =
                        appliedAdj
                            .Sum(x => x.Amount),
                    UnappliedItems =
                        unappliedAdj
                            .Select(x =>
                                new AdjustmentDetailDto
                                {
                                    AdjustmentId =
                                        x.Id,
                                    Title =
                                        x.Title,
                                    Type =
                                        x.Type,
                                    Amount =
                                        x.Amount,
                                })
                            .ToList(),
                };

            if (unappliedAdj.Any())
            {
                employeeIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "ADJUSTMENT_UNAPPLIED",
                        Severity = "Warning",
                        Category =
                            "Adjustments",
                        Message =
                            $"{unappliedAdj.Count} adjustment(s) totaling {unappliedAdj.Sum(x => x.Amount):N2} were not applied to this payroll.",
                        EmployeeId =
                            payroll.EmployeeId,
                        EmployeeName =
                            payroll.EmployeeName,
                        PayrollId =
                            payroll.Id,
                    });
            }

            // ── Loan check ──
            var employeeLoans =
                loanInstallments
                    .Where(x =>
                        x.EmployeeId ==
                        payroll.EmployeeId)
                    .ToList();

            var loanCheck =
                new LoanCheckDto
                {
                    TotalActiveLoans =
                        employeeLoans
                            .Select(x =>
                                x.LoanId)
                            .Distinct()
                            .Count(),
                    PendingInstallments =
                        employeeLoans.Count,
                    AppliedInstallments = 0,
                    TotalPendingAmount =
                        employeeLoans
                            .Sum(x => x.Amount),
                    PendingItems =
                        employeeLoans
                            .Select(x =>
                                new LoanInstallmentDetailDto
                                {
                                    LoanId =
                                        x.LoanId,
                                    LoanTitle =
                                        x.LoanTitle,
                                    InstallmentNumber =
                                        x.InstallmentNumber,
                                    Amount =
                                        x.Amount,
                                    Status =
                                        x.Status,
                                })
                            .ToList(),
                };

            if (employeeLoans.Any())
            {
                employeeIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "LOAN_PENDING_INSTALLMENTS",
                        Severity = "Warning",
                        Category =
                            "Loans",
                        Message =
                            $"{employeeLoans.Count} loan installment(s) totaling {employeeLoans.Sum(x => x.Amount):N2} are pending for this period.",
                        EmployeeId =
                            payroll.EmployeeId,
                        EmployeeName =
                            payroll.EmployeeName,
                        PayrollId =
                            payroll.Id,
                    });
            }

            // ── Attendance check ──
            var attendanceData =
                attendanceItems
                .FirstOrDefault(x =>
                    x.EmployeeId ==
                    payroll.EmployeeId);

            var attendanceCheck =
                new AttendanceCheckDto
                {
                    TotalAttendanceDeductionItems =
                        attendanceData?.Count ?? 0,
                    TotalAttendanceDeductionAmount =
                        attendanceData?.TotalAmount ?? 0,
                    HasAttendanceData =
                        attendanceData != null &&
                        attendanceData.TotalAmount > 0,
                };

            // ── Duplicate check ──
            if (duplicateEmployeeIds
                .Contains(payroll.EmployeeId))
            {
                employeeIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "DUPLICATE_PAYROLL",
                        Severity = "Error",
                        Category =
                            "DuplicatePayroll",
                        Message =
                            "Multiple payroll records found for this employee in the same period.",
                        EmployeeId =
                            payroll.EmployeeId,
                        EmployeeName =
                            payroll.EmployeeName,
                        PayrollId =
                            payroll.Id,
                    });
            }

            // ── Determine status ──
            var errorCount =
                employeeIssues
                    .Count(x =>
                        x.Severity == "Error");

            var warningCount =
                employeeIssues
                    .Count(x =>
                        x.Severity == "Warning");

            var status =
                errorCount > 0
                    ? "Error"
                    : warningCount > 0
                        ? "Warning"
                        : "Reconciled";

            employeeItems.Add(
                new PayrollReconciliationItemDto
                {
                    EmployeeId =
                        payroll.EmployeeId,
                    EmployeeName =
                        payroll.EmployeeName,
                    Department =
                        payroll.Department,
                    PayrollId =
                        payroll.Id,
                    PayrollStatus =
                        payroll.Status,
                    GrossSalary =
                        payroll.GrossSalary,
                    TotalAllowances =
                        payroll.TotalAllowances,
                    TotalOvertime =
                        payroll.TotalOvertime,
                    TotalDeductions =
                        payroll.TotalDeductions,
                    NetSalary =
                        payroll.NetSalary,
                    BankTransferAmount =
                        payroll.NetSalary,
                    ReconciliationStatus =
                        status,
                    ErrorCount =
                        errorCount,
                    WarningCount =
                        warningCount,
                    ArithmeticCheck =
                        arithmeticCheck,
                    ItemCheck =
                        itemCheck,
                    BankTransferCheck =
                        bankCheck,
                    AdjustmentCheck =
                        adjustmentCheck,
                    LoanCheck =
                        loanCheck,
                    AttendanceCheck =
                        attendanceCheck,
                    Issues =
                        employeeIssues,
                });

            allIssues.AddRange(
                employeeIssues);
        }

        // ── Missing employee issues ────────────────────────
        foreach (var missing in missingEmployees)
        {
            allIssues.Add(
                new ReconciliationIssueDto
                {
                    Code =
                        "MISSING_PAYROLL",
                    Severity = "Error",
                    Category =
                        "MissingPayroll",
                    Message =
                        $"No payroll record found for active employee {missing.Name} ({missing.Department}).",
                    EmployeeId =
                        missing.Id,
                    EmployeeName =
                        missing.Name,
                });

            employeeItems.Add(
                new PayrollReconciliationItemDto
                {
                    EmployeeId =
                        missing.Id,
                    EmployeeName =
                        missing.Name,
                    Department =
                        missing.Department,
                    ReconciliationStatus =
                        "Error",
                    ErrorCount = 1,
                    WarningCount = 0,
                    Issues =
                    [
                        new ReconciliationIssueDto
                        {
                            Code =
                                "MISSING_PAYROLL",
                            Severity =
                                "Error",
                            Category =
                                "MissingPayroll",
                            Message =
                                $"No payroll record found for active employee.",
                            EmployeeId =
                                missing.Id,
                            EmployeeName =
                                missing.Name,
                        }
                    ],
                });
        }

        // ── Duplicate employee issues (extra payroll rows) ─
        foreach (var dup in duplicateGroups)
        {
            foreach (var extraPayroll in
                payrolls
                    .Where(x =>
                        x.EmployeeId ==
                        dup.EmployeeId)
                    .Skip(1))
            {
                allIssues.Add(
                    new ReconciliationIssueDto
                    {
                        Code =
                            "DUPLICATE_PAYROLL",
                        Severity = "Error",
                        Category =
                            "DuplicatePayroll",
                        Message =
                            $"Duplicate payroll record (PayrollId={extraPayroll.Id}) for employee {dup.Names}.",
                        EmployeeId =
                            dup.EmployeeId,
                        EmployeeName =
                            dup.Names,
                        PayrollId =
                            extraPayroll.Id,
                    });
            }
        }

        // ── Aggregate totals ───────────────────────────────
        var matchedCount =
            employeeItems
                .Count(x =>
                    x.ReconciliationStatus ==
                    "Reconciled");

        var mismatchedCount =
            employeeItems
                .Count(x =>
                    x.ReconciliationStatus !=
                    "Reconciled" &&
                    x.PayrollId.HasValue);

        var summary =
            new PayrollReconciliationSummaryDto
        {
            TotalExpectedEmployees =
                activeEmployeeIds.Count,
            TotalPayrollRecords =
                payrolls.Count,
            MatchedCount =
                matchedCount,
            MismatchedCount =
                mismatchedCount,
            MissingRecordsCount =
                missingEmployeeIds.Count,
            DuplicateRecordsCount =
                duplicateGroups.Count,
            TotalErrors =
                allIssues
                    .Count(x =>
                        x.Severity ==
                        "Error"),
            TotalWarnings =
                allIssues
                    .Count(x =>
                        x.Severity ==
                        "Warning"),
            AggregateGrossSalary =
                payrolls
                    .Sum(x =>
                        x.GrossSalary),
            AggregateAllowances =
                payrolls
                    .Sum(x =>
                        x.TotalAllowances),
            AggregateOvertime =
                payrolls
                    .Sum(x =>
                        x.TotalOvertime),
            AggregateDeductions =
                payrolls
                    .Sum(x =>
                        x.TotalDeductions),
            AggregateNetSalary =
                payrolls
                    .Sum(x =>
                        x.NetSalary),
            AggregateBankTransferAmount =
                payrolls
                    .Sum(x =>
                        x.NetSalary),
        };

        var result =
            new PayrollReconciliationResultDto
            {
                PeriodId =
                    period.Id,
                PeriodName =
                    $"{period.Month}/{period.Year}",
                PeriodStatus =
                    period.Status,
                Summary =
                    summary,
                Employees =
                    employeeItems
                        .OrderBy(x =>
                            x.Department)
                        .ThenBy(x =>
                            x.EmployeeName)
                        .ToList(),
                Issues =
                    allIssues,
                ReconciledAt =
                    DateTime.UtcNow,
            };

        return Result<PayrollReconciliationResultDto>
            .Succeeded(result);
    }

    public async Task<Result<PayrollComparisonResultDto>> GetPayrollComparisonAsync(
        PayrollComparisonFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        if (filter.BasePeriodId == filter.ComparisonPeriodId)
        {
            return Result<PayrollComparisonResultDto>.Failure(
                "Base period and comparison period must be different.");
        }

        var basePeriod = await _context.PayrollPeriods
            .AsNoTracking()
            .Where(x => x.Id == filter.BasePeriodId)
            .Select(x => new { x.Id, x.Year, x.Month, x.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (basePeriod == null)
        {
            return Result<PayrollComparisonResultDto>.Failure(
                "Base payroll period was not found.");
        }

        var comparisonPeriod = await _context.PayrollPeriods
            .AsNoTracking()
            .Where(x => x.Id == filter.ComparisonPeriodId)
            .Select(x => new { x.Id, x.Year, x.Month, x.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (comparisonPeriod == null)
        {
            return Result<PayrollComparisonResultDto>.Failure(
                "Comparison payroll period was not found.");
        }

        var basePayrollsQuery = _context.Payrolls
            .AsNoTracking()
            .Where(x => x.PayrollPeriodId == filter.BasePeriodId);

        var comparisonPayrollsQuery = _context.Payrolls
            .AsNoTracking()
            .Where(x => x.PayrollPeriodId == filter.ComparisonPeriodId);

        if (filter.DepartmentId.HasValue)
        {
            basePayrollsQuery = basePayrollsQuery.Where(x =>
                x.Employee.DepartmentId == filter.DepartmentId.Value);
            comparisonPayrollsQuery = comparisonPayrollsQuery.Where(x =>
                x.Employee.DepartmentId == filter.DepartmentId.Value);
        }

        var basePayrolls = await basePayrollsQuery
            .Select(x => new
            {
                x.EmployeeId,
                EmployeeName = x.Employee.User.FullName,
                Department = x.Employee.Department.NameEn,
                x.GrossSalary,
                x.TotalAllowances,
                x.TotalOvertime,
                x.TotalDeductions,
                x.NetSalary,
            })
            .ToListAsync(cancellationToken);

        var comparisonPayrolls = await comparisonPayrollsQuery
            .Select(x => new
            {
                x.EmployeeId,
                EmployeeName = x.Employee.User.FullName,
                Department = x.Employee.Department.NameEn,
                x.GrossSalary,
                x.TotalAllowances,
                x.TotalOvertime,
                x.TotalDeductions,
                x.NetSalary,
            })
            .ToListAsync(cancellationToken);

        var baseEmployeeIds = basePayrolls.Select(x => x.EmployeeId).ToHashSet();
        var comparisonEmployeeIds = comparisonPayrolls.Select(x => x.EmployeeId).ToHashSet();

        var commonEmployeeIds = baseEmployeeIds.Intersect(comparisonEmployeeIds).ToHashSet();
        var addedEmployeeIds = comparisonEmployeeIds.Except(baseEmployeeIds).ToHashSet();
        var removedEmployeeIds = baseEmployeeIds.Except(comparisonEmployeeIds).ToHashSet();

        var baseDict = basePayrolls.ToDictionary(x => x.EmployeeId);
        var comparisonDict = comparisonPayrolls.ToDictionary(x => x.EmployeeId);

        var baseGross = basePayrolls.Sum(x => x.GrossSalary);
        var baseAllowances = basePayrolls.Sum(x => x.TotalAllowances);
        var baseOvertime = basePayrolls.Sum(x => x.TotalOvertime);
        var baseDeductions = basePayrolls.Sum(x => x.TotalDeductions);
        var baseNet = basePayrolls.Sum(x => x.NetSalary);

        var compGross = comparisonPayrolls.Sum(x => x.GrossSalary);
        var compAllowances = comparisonPayrolls.Sum(x => x.TotalAllowances);
        var compOvertime = comparisonPayrolls.Sum(x => x.TotalOvertime);
        var compDeductions = comparisonPayrolls.Sum(x => x.TotalDeductions);
        var compNet = comparisonPayrolls.Sum(x => x.NetSalary);

        var metrics = new List<PayrollComparisonMetricDto>
        {
            BuildMetric("Employees Count", basePayrolls.Count, comparisonPayrolls.Count),
            BuildMetric("Gross Salary", baseGross, compGross),
            BuildMetric("Total Allowances", baseAllowances, compAllowances),
            BuildMetric("Total Overtime", baseOvertime, compOvertime),
            BuildMetric("Total Deductions", baseDeductions, compDeductions),
            BuildMetric("Net Salary", baseNet, compNet),
        };

        var employeeComparisons = new List<PayrollComparisonEmployeeDto>();

        foreach (var empId in commonEmployeeIds)
        {
            var b = baseDict[empId];
            var c = comparisonDict[empId];

            var grossVar = c.GrossSalary - b.GrossSalary;
            var allowVar = c.TotalAllowances - b.TotalAllowances;
            var otVar = c.TotalOvertime - b.TotalOvertime;
            var dedVar = c.TotalDeductions - b.TotalDeductions;
            var netVar = c.NetSalary - b.NetSalary;
            var netPct = b.NetSalary != 0
                ? Math.Round(netVar / Math.Abs(b.NetSalary) * 100, 2)
                : (decimal?)null;

            var status = (grossVar != 0 || allowVar != 0 || otVar != 0 || dedVar != 0 || netVar != 0)
                ? "Changed"
                : "Unchanged";

            employeeComparisons.Add(new PayrollComparisonEmployeeDto
            {
                EmployeeId = empId,
                EmployeeName = b.EmployeeName,
                Department = b.Department,
                ComparisonStatus = status,
                BaseGrossSalary = b.GrossSalary,
                ComparisonGrossSalary = c.GrossSalary,
                GrossSalaryVariance = grossVar,
                BaseTotalAllowances = b.TotalAllowances,
                ComparisonTotalAllowances = c.TotalAllowances,
                AllowancesVariance = allowVar,
                BaseTotalOvertime = b.TotalOvertime,
                ComparisonTotalOvertime = c.TotalOvertime,
                OvertimeVariance = otVar,
                BaseTotalDeductions = b.TotalDeductions,
                ComparisonTotalDeductions = c.TotalDeductions,
                DeductionsVariance = dedVar,
                BaseNetSalary = b.NetSalary,
                ComparisonNetSalary = c.NetSalary,
                NetSalaryVariance = netVar,
                NetSalaryPercentageVariance = netPct,
            });
        }

        foreach (var empId in addedEmployeeIds)
        {
            var c = comparisonDict[empId];
            employeeComparisons.Add(new PayrollComparisonEmployeeDto
            {
                EmployeeId = empId,
                EmployeeName = c.EmployeeName,
                Department = c.Department,
                ComparisonStatus = "Added",
                ComparisonGrossSalary = c.GrossSalary,
                ComparisonTotalAllowances = c.TotalAllowances,
                ComparisonTotalOvertime = c.TotalOvertime,
                ComparisonTotalDeductions = c.TotalDeductions,
                ComparisonNetSalary = c.NetSalary,
            });
        }

        foreach (var empId in removedEmployeeIds)
        {
            var b = baseDict[empId];
            employeeComparisons.Add(new PayrollComparisonEmployeeDto
            {
                EmployeeId = empId,
                EmployeeName = b.EmployeeName,
                Department = b.Department,
                ComparisonStatus = "Removed",
                BaseGrossSalary = b.GrossSalary,
                BaseTotalAllowances = b.TotalAllowances,
                BaseTotalOvertime = b.TotalOvertime,
                BaseTotalDeductions = b.TotalDeductions,
                BaseNetSalary = b.NetSalary,
            });
        }

        employeeComparisons = employeeComparisons
            .OrderBy(x => x.ComparisonStatus == "Removed" ? 0 : x.ComparisonStatus == "Added" ? 1 : x.ComparisonStatus == "Changed" ? 2 : 3)
            .ThenBy(x => x.Department)
            .ThenBy(x => x.EmployeeName)
            .ToList();

        var changedCount = employeeComparisons.Count(x => x.ComparisonStatus == "Changed");
        var unchangedCount = employeeComparisons.Count(x => x.ComparisonStatus == "Unchanged");

        var result = new PayrollComparisonResultDto
        {
            BasePeriod = new PayrollComparisonPeriodDto
            {
                PeriodId = basePeriod.Id,
                PeriodName = $"{basePeriod.Month}/{basePeriod.Year}",
                Year = basePeriod.Year,
                Month = basePeriod.Month,
                EmployeesCount = basePayrolls.Count,
            },
            ComparisonPeriod = new PayrollComparisonPeriodDto
            {
                PeriodId = comparisonPeriod.Id,
                PeriodName = $"{comparisonPeriod.Month}/{comparisonPeriod.Year}",
                Year = comparisonPeriod.Year,
                Month = comparisonPeriod.Month,
                EmployeesCount = comparisonPayrolls.Count,
            },
            AggregateMetrics = metrics,
            EmployeeComparisons = employeeComparisons,
            Summary = new PayrollComparisonSummaryDto
            {
                AddedEmployeesCount = addedEmployeeIds.Count,
                RemovedEmployeesCount = removedEmployeeIds.Count,
                ChangedEmployeesCount = changedCount,
                UnchangedEmployeesCount = unchangedCount,
                TotalCommonEmployees = commonEmployeeIds.Count,
            },
            ComparedAt = DateTime.UtcNow,
        };

        return Result<PayrollComparisonResultDto>.Succeeded(result);
    }

    private static PayrollComparisonMetricDto BuildMetric(string name, decimal baseVal, decimal compVal)
    {
        var absoluteVariance = compVal - baseVal;
        decimal? percentageVariance = baseVal != 0
            ? Math.Round(absoluteVariance / Math.Abs(baseVal) * 100, 2)
            : null;

        return new PayrollComparisonMetricDto
        {
            MetricName = name,
            BaseValue = baseVal,
            ComparisonValue = compVal,
            AbsoluteVariance = absoluteVariance,
            PercentageVariance = percentageVariance,
        };
    }
}