using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Authorization.Auth.DTOs;

namespace MicroERP.Application.Features.Authorization.Auth.Interfaces
{
    public interface IdentityService
    {
        Task<Result> RegisterAsync(RegisterDto dto);
        Task<Result<AuthResponseDto>> LoginAsync(LoginDto dto);
        Task<Result<CurrentUserDto>> GetCurrentUserAsync(string userId);
        Task<Result<CreateEmployeeUserResultDto>>CreateEmployeeUserAsync(CreateEmployeeUserDto dto);
        Task<Result> DeleteUserAsync(string userId);
        Task<Result> ActivateUserAsync(string userId);
        Task<Result> DeactivateUserAsync(string userId);
        Task<Result> UpdateEmployeeUserAsync(string userId,string? fullName);
        Task<Result> ChangePasswordAsync(ChangePasswordDto dto);
        Task<Result<ResetPasswordResultDto>> ResetPasswordAsync(string userId);
        Task<Result> ChangeEmailAsync(ChangeEmailDto dto);
        Task<Result> LockUserAsync(string userId);
        Task<Result> UnlockUserAsync(string userId);
        Task<Result<PagedResult<UserListDto>>> GetUsersAsync(string? search, bool? isActive, int pageNumber, int pageSize, CancellationToken cancellationToken = default);
        Task<Result<UserDetailDto>> GetUserByIdAsync(string userId, CancellationToken cancellationToken = default);
        Task<Result<CreateUserResultDto>> CreateUserAsync(CreateUserDto dto, CancellationToken cancellationToken = default);
        Task<Result> UpdateUserAsync(string userId, UpdateUserDto dto, CancellationToken cancellationToken = default);
        Task<Result> ChangeUserNameAsync(string userId, ChangeUserNameDto dto, CancellationToken cancellationToken = default);
    }
}
