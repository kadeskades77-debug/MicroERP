using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Models;
using Microsoft.AspNetCore.Http;

namespace MicroERP.Application.Features.Employees.Interfaces
{
    public interface IEmployeeProfilePhotoService
    {
        Task<Result<string>> SetPhotoAsync(
            int employeeId,
            IFormFile file,
            CancellationToken cancellationToken = default);

        Task<Result> RemovePhotoAsync(
            int employeeId,
            CancellationToken cancellationToken = default);

        Task<Result<FileStreamResult>> GetPhotoAsync(
            int employeeId,
            CancellationToken cancellationToken = default);
    }
}
