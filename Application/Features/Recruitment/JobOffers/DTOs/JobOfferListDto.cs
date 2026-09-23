using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.JobOffers.DTOs;

public class JobOfferListDto
{
    public int Id { get; set; }

    public int JobApplicationId { get; set; }

    public string? VacancyTitle { get; set; }

    public string? CandidateName { get; set; }

    public decimal Salary { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime? ExpiryDate { get; set; }

    public OfferStatus Status { get; set; }

    public DateTime? SentOn { get; set; }

    public DateTime? DecidedOn { get; set; }

    public bool IsActive { get; set; }
}
