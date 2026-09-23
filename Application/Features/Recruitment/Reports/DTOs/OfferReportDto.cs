using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class OfferReportDto
{
    public int OfferId { get; set; }

    public string CandidateName { get; set; } = null!;

    public string? VacancyTitle { get; set; }

    public int JobApplicationId { get; set; }

    public decimal Salary { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime? ExpiryDate { get; set; }

    public OfferStatus Status { get; set; }

    public DateTime? SentOn { get; set; }

    public DateTime? DecisionDate { get; set; }

    public string? DecisionNotes { get; set; }
}
