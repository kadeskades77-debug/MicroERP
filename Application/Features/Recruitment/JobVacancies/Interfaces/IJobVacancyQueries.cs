using MicroERP.Application.Common.Models;
using MicroERP.Domin.Entities.Recruitment;

namespace MicroERP.Application.Features.Recruitment.JobVacancies.Interfaces;

public interface IJobVacancyQueries
{
    Task<JobVacancy?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<PagedResult<JobVacancy>> GetPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<PagedResult<JobVacancy>> GetDeletedPagedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(
        string code,
        int? excludeId = null,
        CancellationToken cancellationToken = default);

    Task<bool> DepartmentExistsAsync(
        int departmentId,
        CancellationToken cancellationToken = default);

    Task<bool> PositionExistsAsync(
        int positionId,
        CancellationToken cancellationToken = default);

    Task<bool> EmployeeExistsAsync(
        int employeeId,
        CancellationToken cancellationToken = default);
}
