using MicroERP.Application.Features.EmployeeAttendance.WorkSchedules.DTOs;
using MicroERP.Application.Features.Employees.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.WorkSchedules.Interfaces
{
    public interface IWorkScheduleQueries
    {
        Task<WorkScheduleDto?> GetByIdAsync(
            int id,
            CancellationToken cancellationToken = default);

        Task<List<WorkScheduleDto>> GetAllAsync(
            CancellationToken cancellationToken = default);

        Task<List<WorkScheduleDto>> GetFilteredAsync(
            WorkScheduleFilterDto filter,
            CancellationToken cancellationToken = default);

        Task<List<EmployeeListDto>> GetEmployeesByScheduleIdAsync(
            int scheduleId,
            CancellationToken cancellationToken = default);
    }
}
