using MicroERP.Application.Common.Files;
using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Employees.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace MicroERP.Application.Features.Employees.Services
{
    public class EmployeeProfilePhotoService : IEmployeeProfilePhotoService
    {
        private const string PhotosFolder = "Employees/Photos";

        private readonly IEmployeeQueries _employeeQueries;
        private readonly IApplicationDbContext _context;
        private readonly IFileStorageService _fileStorage;
        private readonly IFileValidationService _fileValidationService;
        private readonly FileValidationOptions _fileValidationOptions;

        public EmployeeProfilePhotoService(
            IEmployeeQueries employeeQueries,
            IApplicationDbContext context,
            IFileStorageService fileStorage,
            IFileValidationService fileValidationService,
            IOptions<FileValidationSettings> fileValidationOptions)
        {
            _employeeQueries = employeeQueries;
            _context = context;
            _fileStorage = fileStorage;
            _fileValidationService = fileValidationService;
            _fileValidationOptions = fileValidationOptions.Value.ProfilePhotos;
        }

        public async Task<Result<string>> SetPhotoAsync(
            int employeeId,
            IFormFile file,
            CancellationToken cancellationToken = default)
        {
            // =========================================================
            // Validate Request
            // =========================================================

            if (employeeId <= 0)
            {
                return Result<string>.Failure(
                    "Invalid employee ID.");
            }

            if (file is null)
            {
                return Result<string>.Failure(
                    "File is required.");
            }

            // =========================================================
            // Get Employee
            // =========================================================

            var employee =
                await _employeeQueries.GetByIdAsync(
                    employeeId);

            if (employee is null)
            {
                return Result<string>.Failure(
                    "Employee not found.");
            }

            // =========================================================
            // Validate File
            // =========================================================

            var validationResult =
                await _fileValidationService.ValidateAsync(
                    file,
                    _fileValidationOptions,
                    cancellationToken);

            if (!validationResult.Success)
            {
                return Result<string>.Failure(
                    validationResult.Message);
            }

            // =========================================================
            // Store Old Photo Reference
            // =========================================================

            var oldPhotoUrl = employee.ProfilePhotoUrl;

            // =========================================================
            // Save New Physical File
            // =========================================================

            var fileResult =
                await _fileStorage.SaveFileAsync(
                    file,
                    PhotosFolder,
                    cancellationToken);

            if (!fileResult.Success ||
                string.IsNullOrWhiteSpace(fileResult.Data))
            {
                // Saving failed.
                // The existing photo reference and the old
                // physical file remain untouched.
                return Result<string>.Failure(
                    fileResult.Message);
            }

            var newPhotoUrl = fileResult.Data;

            // =========================================================
            // Update Database Reference
            // =========================================================

            employee.ProfilePhotoUrl = newPhotoUrl;

            try
            {
                await _context.SaveChangesAsync(
                    cancellationToken);
            }
            catch
            {
                // DB failed after the new physical file was saved.
                // Remove the newly created physical file.
                // The old photo reference and the old physical
                // file remain untouched.
                await _fileStorage.DeleteFileAsync(
                    newPhotoUrl,
                    CancellationToken.None);

                return Result<string>.Failure(
                    "Unable to save employee profile photo.");
            }

            // =========================================================
            // Delete Old Physical File
            // =========================================================

            if (!string.IsNullOrWhiteSpace(oldPhotoUrl) &&
                !string.Equals(
                    oldPhotoUrl,
                    newPhotoUrl,
                    StringComparison.OrdinalIgnoreCase))
            {
                await _fileStorage.DeleteFileAsync(
                    oldPhotoUrl,
                    CancellationToken.None);
            }

            // =========================================================
            // Return Result
            // =========================================================

            return Result<string>.Succeeded(
                newPhotoUrl,
                "Employee profile photo set successfully.");
        }

        public async Task<Result> RemovePhotoAsync(
            int employeeId,
            CancellationToken cancellationToken = default)
        {
            // =========================================================
            // Validate Request
            // =========================================================

            if (employeeId <= 0)
            {
                return Result.Failure(
                    "Invalid employee ID.");
            }

            // =========================================================
            // Get Employee
            // =========================================================

            var employee =
                await _employeeQueries.GetByIdAsync(
                    employeeId);

            if (employee is null)
            {
                return Result.Failure(
                    "Employee not found.");
            }

            // =========================================================
            // Validate Existing Photo
            // =========================================================

            var oldPhotoUrl = employee.ProfilePhotoUrl;

            if (string.IsNullOrWhiteSpace(oldPhotoUrl))
            {
                return Result.Failure(
                    "Employee profile photo does not exist.");
            }

            // =========================================================
            // Clear Database Reference
            // =========================================================

            employee.ProfilePhotoUrl = null;

            try
            {
                await _context.SaveChangesAsync(
                    cancellationToken);
            }
            catch
            {
                // DB failed.
                // Keep the previous reference so the database
                // never points to a file that was deleted.
                employee.ProfilePhotoUrl = oldPhotoUrl;

                return Result.Failure(
                    "Unable to remove employee profile photo.");
            }

            // =========================================================
            // Delete Physical File
            // =========================================================

            var fileResult =
                await _fileStorage.DeleteFileAsync(
                    oldPhotoUrl,
                    cancellationToken);

            // =========================================================
            // Return Result
            // =========================================================

            if (!fileResult.Success)
            {
                return Result.Succeeded(
                    "Profile photo removed from the system, but the physical file could not be removed.");
            }

            return Result.Succeeded(
                "Employee profile photo removed successfully.");
        }

        public async Task<Result<FileStreamResult>> GetPhotoAsync(
            int employeeId,
            CancellationToken cancellationToken = default)
        {
            // =========================================================
            // Validate Request
            // =========================================================

            if (employeeId <= 0)
            {
                return Result<FileStreamResult>.Failure(
                    "Invalid employee ID.");
            }

            // =========================================================
            // Get Employee
            // =========================================================

            var employee =
                await _employeeQueries.GetByIdAsync(
                    employeeId);

            if (employee is null)
            {
                return Result<FileStreamResult>.Failure(
                    "Employee not found.");
            }

            // =========================================================
            // Validate Existing Photo
            // =========================================================

            var photoUrl = employee.ProfilePhotoUrl;

            if (string.IsNullOrWhiteSpace(photoUrl))
            {
                return Result<FileStreamResult>.Failure(
                    "Employee profile photo does not exist.");
            }

            // =========================================================
            // Read Physical File
            // =========================================================

            var fileResult =
                await _fileStorage.GetFileAsync(
                    photoUrl,
                    cancellationToken);

            if (!fileResult.Success ||
                fileResult.Data is null)
            {
                return Result<FileStreamResult>.Failure(
                    fileResult.Message);
            }

            // =========================================================
            // Return Result
            // =========================================================

            return Result<FileStreamResult>.Succeeded(
                fileResult.Data);
        }
    }
}
