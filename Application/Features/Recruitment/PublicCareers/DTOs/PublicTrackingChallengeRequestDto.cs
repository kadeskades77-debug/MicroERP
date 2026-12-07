namespace MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;

/// <summary>
/// Public tracking-challenge request. The response never discloses
/// whether the reference or email matched an application.
/// </summary>
public class PublicTrackingChallengeRequestDto
{
    public string ApplicationReference { get; set; } = null!;

    public string Email { get; set; } = null!;
}
