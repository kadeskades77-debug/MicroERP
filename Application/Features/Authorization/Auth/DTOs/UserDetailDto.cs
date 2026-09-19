namespace MicroERP.Application.Features.Authorization.Auth.DTOs;

public class UserDetailDto
{
    public string Id { get; set; } = null!;
    public string UserName { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string FullName { get; set; } = null!;
    public bool IsActive { get; set; }
    public bool IsLockedOut { get; set; }
    public int? EmployeeId { get; set; }
    public string? EmployeeName { get; set; }
    public List<string> Roles { get; set; } = [];
    public List<string> DirectPermissionGroupKeys { get; set; } = [];
}
