namespace MicroERP.Application.Features.Recruitment.Applications.DTOs;

public class RejectJobApplicationDto
{
    public string Reason { get; set; } = null!;

    public string? ScreeningNotes { get; set; }
}
