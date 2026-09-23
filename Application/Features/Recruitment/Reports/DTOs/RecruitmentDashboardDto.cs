namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class RecruitmentDashboardDto
{
    public int OpenVacancies { get; set; }

    public int TotalCandidates { get; set; }

    public int TotalApplications { get; set; }

    public int TotalInterviews { get; set; }

    public int PendingOffers { get; set; }

    public int TotalHires { get; set; }

    public double? AverageTimeToHireDays { get; set; }

    public double ApplicationToHireConversionRate { get; set; }
}
