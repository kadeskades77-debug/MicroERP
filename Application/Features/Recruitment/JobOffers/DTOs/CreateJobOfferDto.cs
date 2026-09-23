namespace MicroERP.Application.Features.Recruitment.JobOffers.DTOs;

public class CreateJobOfferDto
{
    public int JobApplicationId { get; set; }

    public decimal Salary { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime ExpiryDate { get; set; }

    public string? Benefits { get; set; }

    public string? TermsNotes { get; set; }
}
