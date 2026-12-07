namespace MicroERP.Application.Features.Authorization.SuperAdminPromotion.DTOs;

public class SuperAdminPromotionUserDto
{
    public string Id { get; set; } = null!;

    public string FullName { get; set; } = null!;

    public string? Email { get; set; }

    public bool IsActive { get; set; }

    public bool IsSuperAdmin { get; set; }

    public bool IsPromoter { get; set; }

    public bool IsPromotionManager { get; set; }
}

public class SuperAdminPromotionRequestDto
{
    public string UserId { get; set; } = null!;
}
