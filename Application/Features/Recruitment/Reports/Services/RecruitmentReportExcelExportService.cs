using MicroERP.Application.Common.Excel.Interfaces;
using MicroERP.Application.Common.Excel.Models;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.Reports.DTOs;
using MicroERP.Application.Features.Recruitment.Reports.Interfaces;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Recruitment.Reports.Services;

public class RecruitmentReportExcelExportService
    : IRecruitmentReportExcelExportService
{
    private readonly IRecruitmentReportQueries _queries;
    private readonly IExcelExportService _excelExporter;

    public RecruitmentReportExcelExportService(
        IRecruitmentReportQueries queries,
        IExcelExportService excelExporter)
    {
        _queries = queries;
        _excelExporter = excelExporter;
    }

    public async Task<Result<byte[]>> ExportVacancyReportAsync(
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

            var sheet = new ExcelSheetData
            {
                SheetName = "Vacancy Report",
                Headers = VacancyHeaders,
                Rows = result.Data
                    .Select(CreateVacancyRow)
                    .ToList()
            };

            return Result<byte[]>.Succeeded(
                _excelExporter.Export(sheet));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to export vacancy report.");
        }
    }

    public async Task<Result<byte[]>> ExportCandidateReportAsync(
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

            var sheet = new ExcelSheetData
            {
                SheetName = "Candidate Report",
                Headers = CandidateHeaders,
                Rows = result.Data
                    .Select(CreateCandidateRow)
                    .ToList()
            };

            return Result<byte[]>.Succeeded(
                _excelExporter.Export(sheet));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to export candidate report.");
        }
    }

    public async Task<Result<byte[]>> ExportApplicationPipelineReportAsync(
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

            var sheet = new ExcelSheetData
            {
                SheetName = "Application Pipeline",
                Headers = PipelineHeaders,
                Rows = CreatePipelineRows(result.Data)
            };

            return Result<byte[]>.Succeeded(
                _excelExporter.Export(sheet));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to export application pipeline report.");
        }
    }

    public async Task<Result<byte[]>> ExportInterviewReportAsync(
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

            var sheet = new ExcelSheetData
            {
                SheetName = "Interview Report",
                Headers = InterviewHeaders,
                Rows = result.Data
                    .Select(CreateInterviewRow)
                    .ToList()
            };

            return Result<byte[]>.Succeeded(
                _excelExporter.Export(sheet));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to export interview report.");
        }
    }

    public async Task<Result<byte[]>> ExportOfferReportAsync(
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

            var sheet = new ExcelSheetData
            {
                SheetName = "Offer Report",
                Headers = OfferHeaders,
                Rows = result.Data
                    .Select(CreateOfferRow)
                    .ToList()
            };

            return Result<byte[]>.Succeeded(
                _excelExporter.Export(sheet));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to export offer report.");
        }
    }

    public async Task<Result<byte[]>> ExportHiringReportAsync(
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

            var sheet = new ExcelSheetData
            {
                SheetName = "Hiring Report",
                Headers = HiringHeaders,
                Rows = result.Data
                    .Select(CreateHiringRow)
                    .ToList()
            };

            return Result<byte[]>.Succeeded(
                _excelExporter.Export(sheet));
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return Result<byte[]>.Failure(
                "Failed to export hiring report.");
        }
    }

    //======================== Row Mappers ====================

    private static ExcelSheetRow CreateVacancyRow(
        VacancyReportDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.VacancyId,
                item.Code,
                item.Title,
                item.Department ?? string.Empty,
                item.Position ?? string.Empty,
                item.EmploymentType.ToString(),
                item.NumberOfOpenings,
                item.Status.ToString(),
                item.PublishedOn,
                item.ClosedOn,
                item.ExpiresOn,
                item.HiringManager ?? string.Empty,
                item.Recruiter ?? string.Empty,
                item.ApplicationCount,
                item.InterviewingCount,
                item.OfferCount,
                item.HiredCount
            ]
        };
    }

    private static ExcelSheetRow CreateCandidateRow(
        CandidateReportDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.CandidateId,
                item.FullName,
                item.Email ?? string.Empty,
                item.Phone ?? string.Empty,
                item.Source.ToString(),
                item.CurrentTitle ?? string.Empty,
                item.YearsOfExperience,
                item.ExpectedSalary,
                item.ApplicationCount,
                item.ActiveApplicationCount,
                item.HiredApplicationCount,
                item.RejectedApplicationCount,
                item.LatestApplicationStatus?.ToString()
                    ?? string.Empty,
                item.CreatedOn
            ]
        };
    }

    private static List<ExcelSheetRow> CreatePipelineRows(
        ApplicationPipelineReportDto item)
    {
        return
        [
            CreatePipelineRow("Submitted", item.Submitted),
            CreatePipelineRow("Screening", item.Screening),
            CreatePipelineRow("Interviewing", item.Interviewing),
            CreatePipelineRow("Offer", item.Offer),
            CreatePipelineRow("Hired", item.Hired),
            CreatePipelineRow("Rejected", item.Rejected),
            CreatePipelineRow("Withdrawn", item.Withdrawn),
            CreatePipelineRow("Cancelled", item.Cancelled),
            CreatePipelineRow("Total", item.Total)
        ];
    }

    private static ExcelSheetRow CreatePipelineRow(
        string status,
        int count)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values = [status, count]
        };
    }

    private static ExcelSheetRow CreateInterviewRow(
        InterviewReportDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.InterviewId,
                item.CandidateName,
                item.VacancyTitle ?? string.Empty,
                item.InterviewType.ToString(),
                item.InterviewerName ?? string.Empty,
                item.ScheduledOn,
                item.DurationMinutes,
                item.Status.ToString(),
                item.RoundNumber,
                item.CompletedOn,
                item.HasEvaluation ? "Yes" : "No",
                item.Recommendation?.ToString() ?? string.Empty
            ]
        };
    }

    private static ExcelSheetRow CreateOfferRow(
        OfferReportDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.OfferId,
                item.CandidateName,
                item.VacancyTitle ?? string.Empty,
                item.JobApplicationId,
                item.Salary,
                item.StartDate,
                item.ExpiryDate,
                item.Status.ToString(),
                item.SentOn,
                item.DecisionDate,
                item.DecisionNotes ?? string.Empty
            ]
        };
    }

    private static ExcelSheetRow CreateHiringRow(
        HiringReportDto item)
    {
        return new ExcelSheetRow
        {
            Type = ExcelRowType.Data,
            Values =
            [
                item.CandidateName,
                item.VacancyTitle ?? string.Empty,
                item.DepartmentName ?? string.Empty,
                item.PositionName ?? string.Empty,
                item.EmployeeId,
                item.HireDate,
                item.HireSalary,
                item.JobApplicationId,
                item.OfferId,
                item.RecruiterName ?? string.Empty,
                item.HiringManagerName ?? string.Empty
            ]
        };
    }

    //======================== Headers ====================

    private static readonly IReadOnlyList<string> VacancyHeaders =
    [
        "Vacancy ID",
        "Code",
        "Title",
        "Department",
        "Position",
        "Employment Type",
        "Number Of Openings",
        "Status",
        "Published On",
        "Closed On",
        "Expires On",
        "Hiring Manager",
        "Recruiter",
        "Application Count",
        "Interviewing Count",
        "Offer Count",
        "Hired Count"
    ];

    private static readonly IReadOnlyList<string> CandidateHeaders =
    [
        "Candidate ID",
        "Full Name",
        "Email",
        "Phone",
        "Source",
        "Current Title",
        "Years Of Experience",
        "Expected Salary",
        "Application Count",
        "Active Application Count",
        "Hired Application Count",
        "Rejected Application Count",
        "Latest Application Status",
        "Created On"
    ];

    private static readonly IReadOnlyList<string> PipelineHeaders =
    [
        "Status",
        "Count"
    ];

    private static readonly IReadOnlyList<string> InterviewHeaders =
    [
        "Interview ID",
        "Candidate",
        "Vacancy",
        "Interview Type",
        "Interviewer",
        "Scheduled On",
        "Duration (Minutes)",
        "Status",
        "Round Number",
        "Completed On",
        "Evaluation Available",
        "Recommendation"
    ];

    private static readonly IReadOnlyList<string> OfferHeaders =
    [
        "Offer ID",
        "Candidate",
        "Vacancy",
        "Application ID",
        "Salary",
        "Start Date",
        "Expiry Date",
        "Status",
        "Sent On",
        "Decision Date",
        "Decision Notes"
    ];

    private static readonly IReadOnlyList<string> HiringHeaders =
    [
        "Candidate",
        "Vacancy",
        "Department",
        "Position",
        "Employee ID",
        "Hire Date",
        "Hire Salary",
        "Application ID",
        "Offer ID",
        "Recruiter",
        "Hiring Manager"
    ];
}
