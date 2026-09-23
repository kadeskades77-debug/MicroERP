using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Reports.DTOs;
using MicroERP.Application.Features.Recruitment.Reports.Interfaces;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MicroERP.Application.Features.Recruitment.Reports.Services;

public class RecruitmentReportPdfService
    : IRecruitmentReportPdfService
{
    private readonly IRecruitmentReportQueries _queries;

    public RecruitmentReportPdfService(
        IRecruitmentReportQueries queries)
    {
        _queries = queries;
    }

    public async Task<Result<byte[]>> GenerateVacancyReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetVacancyReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>.Failure(
                    result.Message ??
                    "Failed to get vacancy report.");
            }

            var rows = result.Data
                .Select(x => new[]
                {
                    x.VacancyId.ToString(),
                    x.Code,
                    x.Title,
                    x.Department ?? string.Empty,
                    x.Position ?? string.Empty,
                    x.EmploymentType.ToString(),
                    x.NumberOfOpenings.ToString(),
                    x.Status.ToString(),
                    FormatDate(x.PublishedOn),
                    FormatDate(x.ClosedOn),
                    FormatDate(x.ExpiresOn),
                    x.HiringManager ?? string.Empty,
                    x.Recruiter ?? string.Empty,
                    x.ApplicationCount.ToString(),
                    x.InterviewingCount.ToString(),
                    x.OfferCount.ToString(),
                    x.HiredCount.ToString()
                })
                .ToList();

            return Result<byte[]>.Succeeded(
                GenerateTablePdf(
                    "VACANCY REPORT",
                    VacancyHeaders,
                    rows));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to generate vacancy report PDF.");
        }
    }

    public async Task<Result<byte[]>> GenerateCandidateReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetCandidateReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>.Failure(
                    result.Message ??
                    "Failed to get candidate report.");
            }

            var rows = result.Data
                .Select(x => new[]
                {
                    x.CandidateId.ToString(),
                    x.FullName,
                    x.Email ?? string.Empty,
                    x.Phone ?? string.Empty,
                    x.Source.ToString(),
                    x.CurrentTitle ?? string.Empty,
                    x.YearsOfExperience.ToString(),
                    x.ExpectedSalary?.ToString() ?? string.Empty,
                    x.ApplicationCount.ToString(),
                    x.ActiveApplicationCount.ToString(),
                    x.HiredApplicationCount.ToString(),
                    x.RejectedApplicationCount.ToString(),
                    x.LatestApplicationStatus?.ToString()
                        ?? string.Empty,
                    FormatDate(x.CreatedOn)
                })
                .ToList();

            return Result<byte[]>.Succeeded(
                GenerateTablePdf(
                    "CANDIDATE REPORT",
                    CandidateHeaders,
                    rows));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to generate candidate report PDF.");
        }
    }

    public async Task<Result<byte[]>> GenerateApplicationPipelineReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetApplicationPipelineReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>.Failure(
                    result.Message ??
                    "Failed to get application pipeline report.");
            }

            var item = result.Data;

            var rows = new List<string[]>
            {
                new[] { "Submitted", item.Submitted.ToString() },
                new[] { "Screening", item.Screening.ToString() },
                new[] { "Interviewing", item.Interviewing.ToString() },
                new[] { "Offer", item.Offer.ToString() },
                new[] { "Hired", item.Hired.ToString() },
                new[] { "Rejected", item.Rejected.ToString() },
                new[] { "Withdrawn", item.Withdrawn.ToString() },
                new[] { "Cancelled", item.Cancelled.ToString() },
                new[] { "Total", item.Total.ToString() }
            };

            return Result<byte[]>.Succeeded(
                GenerateTablePdf(
                    "APPLICATION PIPELINE REPORT",
                    PipelineHeaders,
                    rows));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to generate application pipeline report PDF.");
        }
    }

    public async Task<Result<byte[]>> GenerateInterviewReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetInterviewReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>.Failure(
                    result.Message ??
                    "Failed to get interview report.");
            }

            var rows = result.Data
                .Select(x => new[]
                {
                    x.InterviewId.ToString(),
                    x.CandidateName,
                    x.VacancyTitle ?? string.Empty,
                    x.InterviewType.ToString(),
                    x.InterviewerName ?? string.Empty,
                    FormatDate(x.ScheduledOn),
                    x.DurationMinutes.ToString(),
                    x.Status.ToString(),
                    x.RoundNumber.ToString(),
                    FormatDate(x.CompletedOn),
                    x.HasEvaluation ? "Yes" : "No",
                    x.Recommendation?.ToString() ?? string.Empty
                })
                .ToList();

            return Result<byte[]>.Succeeded(
                GenerateTablePdf(
                    "INTERVIEW REPORT",
                    InterviewHeaders,
                    rows));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to generate interview report PDF.");
        }
    }

    public async Task<Result<byte[]>> GenerateOfferReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetOfferReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>.Failure(
                    result.Message ??
                    "Failed to get offer report.");
            }

            var rows = result.Data
                .Select(x => new[]
                {
                    x.OfferId.ToString(),
                    x.CandidateName,
                    x.VacancyTitle ?? string.Empty,
                    x.JobApplicationId.ToString(),
                    x.Salary.ToString(),
                    FormatDate(x.StartDate),
                    FormatDate(x.ExpiryDate),
                    x.Status.ToString(),
                    FormatDate(x.SentOn),
                    FormatDate(x.DecisionDate),
                    x.DecisionNotes ?? string.Empty
                })
                .ToList();

            return Result<byte[]>.Succeeded(
                GenerateTablePdf(
                    "OFFER REPORT",
                    OfferHeaders,
                    rows));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to generate offer report PDF.");
        }
    }

    public async Task<Result<byte[]>> GenerateHiringReportPdfAsync(
        RecruitmentReportFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result =
                await _queries.GetHiringReportAsync(
                    filter,
                    cancellationToken);

            if (!result.Success || result.Data == null)
            {
                return Result<byte[]>.Failure(
                    result.Message ??
                    "Failed to get hiring report.");
            }

            var rows = result.Data
                .Select(x => new[]
                {
                    x.CandidateName,
                    x.VacancyTitle ?? string.Empty,
                    x.DepartmentName ?? string.Empty,
                    x.PositionName ?? string.Empty,
                    x.EmployeeId?.ToString() ?? string.Empty,
                    FormatDate(x.HireDate),
                    x.HireSalary?.ToString() ?? string.Empty,
                    x.JobApplicationId.ToString(),
                    x.OfferId?.ToString() ?? string.Empty,
                    x.RecruiterName ?? string.Empty,
                    x.HiringManagerName ?? string.Empty
                })
                .ToList();

            return Result<byte[]>.Succeeded(
                GenerateTablePdf(
                    "HIRING REPORT",
                    HiringHeaders,
                    rows));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to generate hiring report PDF.");
        }
    }

    // =========================================================
    // PDF Composition
    // =========================================================

    private static byte[] GenerateTablePdf(
        string title,
        IReadOnlyList<string> headers,
        IReadOnlyList<string[]> rows)
    {
        var document =
            Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(30);
                    page.DefaultTextStyle(x => x.FontSize(8));

                    page.Content().Column(column =>
                    {
                        column.Spacing(10);

                        column.Item()
                            .AlignCenter()
                            .Text(title)
                            .Bold()
                            .FontSize(16);

                        column.Item()
                            .Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    foreach (var _ in headers)
                                        columns.RelativeColumn();
                                });

                                table.Header(header =>
                                {
                                    foreach (var text in headers)
                                    {
                                        header.Cell()
                                            .Background(
                                                Colors.Grey.Lighten2)
                                            .Border(1)
                                            .Padding(4)
                                            .AlignMiddle()
                                            .AlignCenter()
                                            .Text(text)
                                            .Bold();
                                    }
                                });

                                foreach (var row in rows)
                                {
                                    foreach (var value in row)
                                    {
                                        table.Cell()
                                            .BorderBottom(1)
                                            .Padding(4)
                                            .AlignMiddle()
                                            .Text(value);
                                    }
                                }
                            });
                    });

                    page.Footer()
                        .AlignCenter()
                        .Text("Generated by Micro ERP")
                        .FontSize(8);
                });
            });

        return document.GeneratePdf();
    }

    private static string FormatDate(DateTime? value)
    {
        return value?.ToString("yyyy-MM-dd") ?? string.Empty;
    }

    private static string FormatDate(DateTime value)
    {
        return value.ToString("yyyy-MM-dd");
    }

    // =========================================================
    // Headers
    // =========================================================

    private static readonly IReadOnlyList<string> VacancyHeaders =
    [
        "ID",
        "Code",
        "Title",
        "Department",
        "Position",
        "Type",
        "Openings",
        "Status",
        "Published",
        "Closed",
        "Expires",
        "Hiring Manager",
        "Recruiter",
        "Apps",
        "Interviewing",
        "Offers",
        "Hired"
    ];

    private static readonly IReadOnlyList<string> CandidateHeaders =
    [
        "ID",
        "Full Name",
        "Email",
        "Phone",
        "Source",
        "Title",
        "Exp.",
        "Salary",
        "Apps",
        "Active",
        "Hired",
        "Rejected",
        "Latest Status",
        "Created"
    ];

    private static readonly IReadOnlyList<string> PipelineHeaders =
    [
        "Status",
        "Count"
    ];

    private static readonly IReadOnlyList<string> InterviewHeaders =
    [
        "ID",
        "Candidate",
        "Vacancy",
        "Type",
        "Interviewer",
        "Scheduled",
        "Min.",
        "Status",
        "Round",
        "Completed",
        "Eval.",
        "Recommendation"
    ];

    private static readonly IReadOnlyList<string> OfferHeaders =
    [
        "ID",
        "Candidate",
        "Vacancy",
        "Application",
        "Salary",
        "Start",
        "Expiry",
        "Status",
        "Sent",
        "Decision",
        "Notes"
    ];

    private static readonly IReadOnlyList<string> HiringHeaders =
    [
        "Candidate",
        "Vacancy",
        "Department",
        "Position",
        "Employee",
        "Hire Date",
        "Salary",
        "Application",
        "Offer",
        "Recruiter",
        "Hiring Manager"
    ];
}
