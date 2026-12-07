using MicroERP.Domin.Common;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.Recruitment;

public class JobApplication : BaseEntity
{
    public int JobVacancyId { get; set; }

    public int CandidateId { get; set; }

    public ApplicationStatus Status { get; set; } = ApplicationStatus.Submitted;

    public DateTime AppliedOn { get; set; }

    public string? CoverLetter { get; set; }

    public string? Reference { get; set; }

    public ScreeningResult ScreeningResult { get; set; } = ScreeningResult.None;

    public string? ScreeningNotes { get; set; }

    public string? ScreenedByUserId { get; set; }

    public DateTime? ScreenedOn { get; set; }

    public string? RejectionReason { get; set; }

    public string? RejectedByUserId { get; set; }

    public DateTime? RejectedOn { get; set; }

    public DateTime? WithdrawnOn { get; set; }

    public int? HiredEmployeeId { get; set; }

    public DateTime? HiredOn { get; set; }

    public decimal? HireSalary { get; set; }

    public JobVacancy JobVacancy { get; set; } = null!;

    public Candidate Candidate { get; set; } = null!;

    public Employee? HiredEmployee { get; set; }

    public ICollection<Interview> Interviews { get; set; }
        = new List<Interview>();

    public ICollection<JobOffer> JobOffers { get; set; }
        = new List<JobOffer>();

    public ICollection<ApplicationHistory> ApplicationHistories { get; set; }
        = new List<ApplicationHistory>();
}
