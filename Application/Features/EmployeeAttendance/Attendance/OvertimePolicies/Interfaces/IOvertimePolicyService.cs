using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.DTOs;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.OvertimePolicies.Interfaces;

public interface IOvertimePolicyService
{
    Task<Result<List<OvertimePolicyDto>>> GetAllAsync(
        CancellationToken cancellationToken = default);


    Task<Result<OvertimePolicyDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default);


    Task<Result<OvertimePolicyDto>> CreateAsync(CreateOvertimePolicyDto dto,
        CancellationToken cancellationToken = default);


    Task<Result<OvertimePolicyDto>> UpdateAsync(
        int id,
        UpdateOvertimePolicyDto dto,
        CancellationToken cancellationToken = default);


    Task<Result> DeleteAsync(int id,
        CancellationToken cancellationToken = default);
}
