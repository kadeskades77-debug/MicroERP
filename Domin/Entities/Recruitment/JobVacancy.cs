using MicroERP.Domin.Common;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;

namespace MicroERP.Domin.Entities.Recruitment;

public class JobVacancy : BaseEntity
{
    public string Code { get; set; } = null!;

    public string TitleAr { get; set; } = null!;

    public string TitleEn { get; set; } = null!;

    public string? DescriptionAr { get; set; }

    public string? DescriptionEn { get; set; }

    public string? Requirements { get; set; }

    public int DepartmentId { get; set; }

    public int PositionId { get; set; }

    public EmploymentType EmploymentType { get; set; } = EmploymentType.FullTime;

    public int NumberOfOpenings { get; set; } = 1;

    public string? Location { get; set; }

    public decimal? MinSalary { get; set; }

    public decimal? MaxSalary { get; set; }

    public int? HiringManagerEmployeeId { get; set; }

    public int? RecruiterEmployeeId { get; set; }

    public VacancyStatus Status { get; set; } = VacancyStatus.Draft;

    public DateTime? PublishedOn { get; set; }

    public DateTime? ClosedOn { get; set; }

    public DateTime? ExpiresOn { get; set; }

    public string? RejectionNotes { get; set; }

    public string? Notes { get; set; }

    public Department Department { get; set; } = null!;

    public Position Position { get; set; } = null!;

    public Employee? HiringManagerEmployee { get; set; }

    public Employee? RecruiterEmployee { get; set; }

    public ICollection<JobApplication> JobApplications { get; set; }
        = new List<JobApplication>();

    public ICollection<JobOffer> JobOffers { get; set; }
        = new List<JobOffer>();
}
