namespace MicroERP.Application.Features.Recruitment.Reports.DTOs;

public class ApplicationPipelineReportDto
{
    public int Submitted { get; set; }

    public int Screening { get; set; }

    public int Interviewing { get; set; }

    public int Offer { get; set; }

    public int Hired { get; set; }

    public int Rejected { get; set; }

    public int Withdrawn { get; set; }

    public int Cancelled { get; set; }

    public int Total { get; set; }
}
