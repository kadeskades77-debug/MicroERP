using MicroERP.Domin.Common;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.Recruitment;

public class JobOffer : BaseEntity
{
    public int JobApplicationId { get; set; }

    public decimal Salary { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime? ExpiryDate { get; set; }

    public string? Benefits { get; set; }

    public string? TermsNotes { get; set; }

    public OfferStatus Status { get; set; } = OfferStatus.Draft;

    public string? SentByUserId { get; set; }

    public DateTime? SentOn { get; set; }

    public string? DecisionByUserId { get; set; }

    public DateTime? DecidedOn { get; set; }

    public string? DecisionNotes { get; set; }

    public JobApplication JobApplication { get; set; } = null!;
}
