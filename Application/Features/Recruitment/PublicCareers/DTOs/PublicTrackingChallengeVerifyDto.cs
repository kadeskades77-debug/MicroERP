namespace MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

/// <summary>
/// Public tracking-challenge verification request.
/// </summary>
public class PublicTrackingChallengeVerifyDto
{
    public string ApplicationReference { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string Code { get; set; } = null!;
}
