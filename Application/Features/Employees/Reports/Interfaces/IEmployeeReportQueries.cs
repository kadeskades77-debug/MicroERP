using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Employees.Reports.DTOs;

namespace MicroERP.Application.Features.Employees.Reports.Interfaces;

public interface IEmployeeReportQueries
{
    Task<Result<EmployeeReportsSummaryDto>> GetSummaryAsync(
        CancellationToken cancellationToken = default);
}
