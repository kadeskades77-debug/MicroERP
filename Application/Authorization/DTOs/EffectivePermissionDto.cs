namespace MicroERP.Application.Authorization.DTOs;

public class EffectivePermissionDto
{
    public string Key { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
}
