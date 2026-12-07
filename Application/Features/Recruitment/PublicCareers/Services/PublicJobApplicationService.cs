using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Files;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;
using MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Services;

public class PublicJobApplicationService : IPublicJobApplicationService
{
    private const string ApplicantCvFolder = "Recruitment/ApplicantCv";

    // Single indistinguishable message for every duplicate/existence
    // outcome so the public endpoint does not disclose whether an
    // email exists on a candidate or an application for the vacancy.
    private const string DuplicateApplicationMessage =
        "An application with this email already exists. Please contact HR if you need to update your application.";

    private readonly IApplicationDbContext _context;
    private readonly IPublicJobApplicationQueries _publicJobApplicationQueries;
    private readonly IApplicationReferenceGenerator _applicationReferenceGenerator;
    private readonly IFileValidationService _fileValidationService;
    private readonly IFileStorageService _fileStorageService;
    private readonly IAuditService _auditService;
    private readonly INotificationService _notificationService;
    private readonly INotificationRecipientResolver _notificationRecipientResolver;
    private readonly ILogger<PublicJobApplicationService> _logger;
    private readonly FileValidationOptions _applicantCvOptions;

    public PublicJobApplicationService(
        IApplicationDbContext context,
        IPublicJobApplicationQueries publicJobApplicationQueries,
        IApplicationReferenceGenerator applicationReferenceGenerator,
        IFileValidationService fileValidationService,
        IFileStorageService fileStorageService,
        IAuditService auditService,
        INotificationService notificationService,
        INotificationRecipientResolver notificationRecipientResolver,
        ILogger<PublicJobApplicationService> logger,
        IOptions<FileValidationSettings> fileValidationOptions)
    {
        _context = context;
        _publicJobApplicationQueries = publicJobApplicationQueries;
        _applicationReferenceGenerator = applicationReferenceGenerator;
        _fileValidationService = fileValidationService;
        _fileStorageService = fileStorageService;
        _auditService = auditService;
        _notificationService = notificationService;
        _notificationRecipientResolver = notificationRecipientResolver;
        _logger = logger;
        _applicantCvOptions =
            fileValidationOptions.Value.ApplicantCv;
    }

    // =========================================================
    // Apply
    // =========================================================

    public async Task<Result<PublicApplyResultDto>> ApplyAsync(
        PublicApplyDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // -------------------------------------------------
            // Validation
            // -------------------------------------------------

            if (dto.JobVacancyId <= 0)
            {
                return Result<PublicApplyResultDto>.Failure(
                    "Invalid job vacancy ID.");
            }

            var fullName = dto.FullName?.Trim();

            if (string.IsNullOrWhiteSpace(fullName) ||
                fullName.Length > 200)
            {
                return Result<PublicApplyResultDto>.Failure(
                    "Full name is required and must not exceed 200 characters.");
            }

            var email = NormalizeEmail(dto.Email);

            if (email is null ||
                email.Length > 200 ||
                !new EmailAddressAttribute().IsValid(email))
            {
                return Result<PublicApplyResultDto>.Failure(
                    "A valid email address is required.");
            }

            var phone = NormalizeOptional(dto.Phone);

            if (phone is not null && phone.Length > 20)
            {
                return Result<PublicApplyResultDto>.Failure(
                    "Phone number must not exceed 20 characters.");
            }

            if (dto.YearsOfExperience.HasValue &&
                (dto.YearsOfExperience.Value < 0 ||
                 dto.YearsOfExperience.Value > 100))
            {
                return Result<PublicApplyResultDto>.Failure(
                    "Years of experience must be between 0 and 100.");
            }

            var coverLetter = NormalizeOptional(dto.CoverLetter);

            if (coverLetter is not null &&
                coverLetter.Length > 5000)
            {
                return Result<PublicApplyResultDto>.Failure(
                    "Cover letter must not exceed 5000 characters.");
            }

            // -------------------------------------------------
            // Vacancy eligibility (verified domain rules)
            // -------------------------------------------------

            var vacancy =
                await _publicJobApplicationQueries.GetVacancyAsync(
                    dto.JobVacancyId,
                    cancellationToken);

            if (vacancy is null)
            {
                return Result<PublicApplyResultDto>.Failure(
                    "Job vacancy not found.");
            }

            if (vacancy.Status != VacancyStatus.Published)
            {
                return Result<PublicApplyResultDto>.Failure(
                    "Job vacancy is not open for applications.");
            }

            if (vacancy.ExpiresOn.HasValue &&
                vacancy.ExpiresOn.Value <= DateTime.UtcNow)
            {
                return Result<PublicApplyResultDto>.Failure(
                    "Job vacancy has expired.");
            }

            // -------------------------------------------------
            // CV upload (required)
            // -------------------------------------------------

            if (dto.CvFile is null || dto.CvFile.Length <= 0)
            {
                return Result<PublicApplyResultDto>.Failure(
                    "CV file is required.");
            }

            var validationResult =
                await _fileValidationService.ValidateAsync(
                    dto.CvFile,
                    _applicantCvOptions,
                    cancellationToken);

            if (!validationResult.Success)
            {
                return Result<PublicApplyResultDto>.Failure(
                    validationResult.Message);
            }

            // -------------------------------------------------
            // Duplicate application prevention
            // -------------------------------------------------

            if (await _publicJobApplicationQueries
                    .ApplicationExistsByEmailForVacancyAsync(
                        dto.JobVacancyId,
                        email,
                        cancellationToken))
            {
                return Result<PublicApplyResultDto>.Failure(
                    DuplicateApplicationMessage);
            }

            // -------------------------------------------------
            // Candidate email collision policy (fail-closed):
            // never create or reuse a candidate record based
            // solely on email equality with an existing record.
            // -------------------------------------------------

            if (await _publicJobApplicationQueries
                    .EmailExistsOnCandidateAsync(
                        email,
                        cancellationToken))
            {
                return Result<PublicApplyResultDto>.Failure(
                    DuplicateApplicationMessage);
            }

            // -------------------------------------------------
            // Application reference
            // -------------------------------------------------

            var reference =
                await _applicationReferenceGenerator.GenerateAsync(
                    cancellationToken);

            // -------------------------------------------------
            // CV file storage
            // -------------------------------------------------

            var fileResult =
                await _fileStorageService.SaveFileAsync(
                    dto.CvFile,
                    ApplicantCvFolder,
                    cancellationToken);

            if (!fileResult.Success ||
                string.IsNullOrWhiteSpace(fileResult.Data))
            {
                return Result<PublicApplyResultDto>.Failure(
                    string.IsNullOrWhiteSpace(fileResult.Message)
                        ? "Unable to save CV file."
                        : fileResult.Message);
            }

            var filePath = fileResult.Data;

            try
            {
                // -------------------------------------------------
                // Persist candidate, application and history
                // -------------------------------------------------

                var candidate = new Candidate
                {
                    FullName = fullName,
                    Email = email,
                    Phone = phone,
                    Source = CandidateSource.CompanyWebsite,
                    YearsOfExperience =
                        dto.YearsOfExperience ?? 0,
                    ResumeFileName = Truncate(
                        Path.GetFileName(dto.CvFile.FileName),
                        255),
                    ResumeStoredFileName = filePath,
                    ResumeContentType =
                        NormalizeOptional(dto.CvFile.ContentType),
                    ResumeFileSize = dto.CvFile.Length
                };

                var application = new JobApplication
                {
                    JobVacancyId = vacancy.Id,
                    Candidate = candidate,
                    Status = ApplicationStatus.Submitted,
                    AppliedOn = DateTime.UtcNow,
                    CoverLetter = coverLetter,
                    Reference = reference
                };

                _context.Candidates.Add(candidate);
                _context.JobApplications.Add(application);
                _context.ApplicationHistories.Add(
                    new ApplicationHistory
                    {
                        JobApplication = application,
                        Action =
                            ApplicationHistoryAction.Created,
                        FromStatus = null,
                        ToStatus =
                            ApplicationStatus.Submitted,
                        Comment = null,
                        ActorUserId = null
                    });

                await _context.SaveChangesAsync(
                    cancellationToken);

                await _auditService.LogAsync(
                    AuditActions.Create,
                    nameof(JobApplication),
                    application.Id.ToString(),
                    null,
                    new
                    {
                        application.JobVacancyId,
                        CandidateId = candidate.Id,
                        application.Status,
                        application.AppliedOn,
                        application.CoverLetter,
                        application.Reference,
                        application.IsActive
                    },
                    cancellationToken);

                await NotifyVacancyTeamAsync(
                    vacancy,
                    application,
                    "New Job Application Received",
                    "A new public application has been submitted for " +
                    $"'{vacancy.TitleEn}'.",
                    cancellationToken);

                return Result<PublicApplyResultDto>.Succeeded(
                    new PublicApplyResultDto
                    {
                        ApplicationReference = reference,
                        VacancyCode = vacancy.Code,
                        VacancyTitleEn = vacancy.TitleEn,
                        AppliedOn = application.AppliedOn
                    },
                    "Application submitted successfully.");
            }
            catch
            {
                // DB failed after the physical file was saved.
                // Remove the newly created physical file.
                await _fileStorageService.DeleteFileAsync(
                    filePath,
                    CancellationToken.None);

                return Result<PublicApplyResultDto>.Failure(
                    "Unable to submit application.");
            }
        }
        catch (Exception)
        {
            return Result<PublicApplyResultDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Helpers
    // =========================================================

    private async Task NotifyVacancyTeamAsync(
        JobVacancy? vacancy,
        JobApplication application,
        string title,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            if (vacancy is null)
                return;

            var employeeIds =
                new[]
                {
                    vacancy.HiringManagerEmployeeId,
                    vacancy.RecruiterEmployeeId
                }
                .Where(x => x.HasValue)
                .Select(x => x!.Value)
                .Distinct()
                .ToList();

            var userIds = new List<string>();

            if (employeeIds.Count > 0)
            {
                userIds =
                    await _context.Employees
                        .AsNoTracking()
                        .Where(x =>
                            employeeIds.Contains(x.Id) &&
                            x.UserId != null)
                        .Select(x => x.UserId!)
                        .Distinct()
                        .ToListAsync(cancellationToken);
            }

            if (userIds.Count == 0)
            {
                var fallbackUserId =
                    await _notificationRecipientResolver
                        .ResolveAdministrativeRecipientAsync(
                            0,
                            vacancy.DepartmentId,
                            cancellationToken);

                if (!string.IsNullOrWhiteSpace(fallbackUserId))
                {
                    userIds.Add(fallbackUserId);

                    _logger.LogInformation(
                        "Fallback in-app notification recipient resolved for job application {ApplicationId} on vacancy {VacancyId}.",
                        application.Id,
                        vacancy.Id);
                }
            }

            if (userIds.Count == 0)
            {
                _logger.LogWarning(
                    "No in-app notification recipient resolved for job application {ApplicationId} on vacancy {VacancyId}.",
                    application.Id,
                    vacancy.Id);
                return;
            }

            foreach (var userId in userIds)
            {
                try
                {
                    var result =
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId = userId!,
                                Title = title,
                                Message = message,
                                Type = NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module = "Recruitment",
                                EntityType = nameof(JobApplication),
                                EntityId = application.Id
                            },
                            cancellationToken);

                    if (!result.Success)
                    {
                        _logger.LogWarning(
                            "In-app notification rejected for job application {ApplicationId} to recipient {RecipientUserId}: {Message}",
                            application.Id,
                            userId,
                            result.Message);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "In-app notification failed for job application {ApplicationId} to recipient {RecipientUserId}.",
                        application.Id,
                        userId);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "In-app notification dispatch failed for job application {ApplicationId}.",
                application.Id);
        }
    }

    private static string? NormalizeEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return value.Trim().ToLower();
    }

    private static string? NormalizeOptional(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return value.Trim();
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return value.Length <= maxLength
            ? value
            : value[..maxLength];
    }
}
