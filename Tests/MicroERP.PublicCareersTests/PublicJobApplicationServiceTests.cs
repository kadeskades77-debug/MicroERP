using MicroERP.Application.Common.Files;
using MicroERP.Application.Features.Notifications.Services;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;
using MicroERP.Application.Features.Recruitment.PublicCareers.Queries;
using MicroERP.Application.Features.Recruitment.PublicCareers.Services;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;
using MicroERP.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MicroERP.PublicCareersTests;

public sealed class PublicJobApplicationServiceTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly PublicJobApplicationService _service;
    private readonly FakeFileStorageService _storage = new();
    private readonly FakeAuditService _audit = new();
    private readonly FakeNotificationService _notifications = new();
    private readonly FakeLogger<PublicJobApplicationService> _logger = new();
    private readonly FixedReferenceGenerator _reference = new();
    private readonly int _openVacancyId;
    private readonly int _draftVacancyId;
    private readonly int _expiredVacancyId;
    private readonly int _departmentId;

    public PublicJobApplicationServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"publiccareers-apply-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        var department = new Department
        {
            Code = "ENG",
            NameAr = "Engineering",
            NameEn = "Engineering"
        };

        var position = new Position
        {
            Code = "DEV",
            NameAr = "Developer",
            NameEn = "Developer"
        };

        _context.Departments.Add(department);
        _context.Positions.Add(position);
        _context.SaveChanges();

        _departmentId = department.Id;

        _openVacancyId = AddVacancy("OPEN", VacancyStatus.Published, null, department.Id, position.Id);
        _draftVacancyId = AddVacancy("DRAFT", VacancyStatus.Draft, null, department.Id, position.Id);
        _expiredVacancyId = AddVacancy("EXPIRED", VacancyStatus.Published, DateTime.UtcNow.AddDays(-1), department.Id, position.Id);

        var queries = new PublicJobApplicationQueries(_context);
        var recipientResolver = new NotificationRecipientResolver(
            _context,
            new EmployeeQueries(_context),
            new DepartmentQueries(_context));

        _service = new PublicJobApplicationService(
            _context,
            queries,
            _reference,
            new FileValidationService(),
            _storage,
            _audit,
            _notifications,
            recipientResolver,
            _logger,
            TestOptions.ApplicantCvOptions());
    }

    public void Dispose() => _context.Dispose();

    private int AddVacancy(
        string code,
        VacancyStatus status,
        DateTime? expiresOn,
        int departmentId,
        int positionId)
    {
        var vacancy = new JobVacancy
        {
            Code = code,
            TitleAr = code,
            TitleEn = code,
            DepartmentId = departmentId,
            PositionId = positionId,
            Status = status,
            ExpiresOn = expiresOn
        };

        _context.JobVacancies.Add(vacancy);
        _context.SaveChanges();

        return vacancy.Id;
    }

    private int AddEmployeeWithUser(string userName, string userId)
    {
        _context.Users.Add(new ApplicationUser
        {
            Id = userId,
            UserName = userName,
            FullName = userName
        });

        var employee = new Employee
        {
            Phone = "0500000000",
            Salary = 5000m,
            HireDate = DateTime.UtcNow,
            UserId = userId,
            DepartmentId = _departmentId
        };

        _context.Employees.Add(employee);
        _context.SaveChanges();

        return employee.Id;
    }

    private void SetDepartmentManager(int employeeId)
    {
        var department =
            _context.Departments.Single(x => x.Id == _departmentId);

        department.ManagerEmployeeId = employeeId;
        department.HasManager = true;

        _context.SaveChanges();
    }

    private void SetOpenVacancyRecruiter(int employeeId)
    {
        var vacancy =
            _context.JobVacancies.Single(x => x.Id == _openVacancyId);

        vacancy.RecruiterEmployeeId = employeeId;

        _context.SaveChanges();
    }

    private static PublicApplyDto ValidDto(int vacancyId, string email = "applicant@example.com")
    {
        return new PublicApplyDto
        {
            JobVacancyId = vacancyId,
            FullName = "Test Applicant",
            Email = email,
            Phone = "0501234567",
            YearsOfExperience = 3,
            CoverLetter = "I would like to apply.",
            CvFile = FakeFormFile.CreatePdf()
        };
    }

    [Fact]
    public async Task ApplyAsync_MissingCv_ReturnsFailure()
    {
        var dto = ValidDto(_openVacancyId);
        dto.CvFile = null;

        var result = await _service.ApplyAsync(dto);

        Assert.False(result.Success);
        Assert.Equal("CV file is required.", result.Message);
        Assert.Empty(_storage.SavedFiles);
        Assert.Equal(0, await _context.JobApplications.CountAsync());
    }

    [Fact]
    public async Task ApplyAsync_DraftVacancy_ReturnsNotOpen()
    {
        var result = await _service.ApplyAsync(ValidDto(_draftVacancyId));

        Assert.False(result.Success);
        Assert.Equal("Job vacancy is not open for applications.", result.Message);
        Assert.Equal(0, await _context.JobApplications.CountAsync());
    }

    [Fact]
    public async Task ApplyAsync_ExpiredVacancy_ReturnsExpired()
    {
        var result = await _service.ApplyAsync(ValidDto(_expiredVacancyId));

        Assert.False(result.Success);
        Assert.Equal("Job vacancy has expired.", result.Message);
        Assert.Equal(0, await _context.JobApplications.CountAsync());
    }

    [Fact]
    public async Task ApplyAsync_UnknownVacancy_ReturnsNotFound()
    {
        var result = await _service.ApplyAsync(ValidDto(999999));

        Assert.False(result.Success);
        Assert.Equal("Job vacancy not found.", result.Message);
    }

    [Fact]
    public async Task ApplyAsync_RejectsDisallowedFileType()
    {
        var dto = ValidDto(_openVacancyId);
        var exeBytes = new byte[] { 0x4D, 0x5A };
        dto.CvFile = new FakeFormFile(exeBytes, "malware.exe", "application/octet-stream");

        var result = await _service.ApplyAsync(dto);

        Assert.False(result.Success);
        Assert.Equal(0, await _context.JobApplications.CountAsync());
        Assert.Empty(_storage.SavedFiles);
    }

    [Fact]
    public async Task ApplyAsync_EmailCollision_FailClosed_DoesNotCreateOrReuse()
    {
        _context.Candidates.Add(new Candidate
        {
            FullName = "Existing Person",
            Email = "taken@example.com",
            Source = CandidateSource.Direct
        });
        _context.SaveChanges();

        var result = await _service.ApplyAsync(ValidDto(_openVacancyId, "taken@example.com"));

        Assert.False(result.Success);
        Assert.Contains("contact HR", result.Message);
        Assert.Equal(1, await _context.Candidates.CountAsync());
        Assert.Equal(0, await _context.JobApplications.CountAsync());
    }

    [Fact]
    public async Task ApplyAsync_DuplicateScenarios_ReturnIdenticalIndistinguishableMessage()
    {
        const string email = "shared@example.com";

        // Scenario 1: email exists on a candidate record (no application for this vacancy).
        _context.Candidates.Add(new Candidate
        {
            FullName = "Global Collision",
            Email = email,
            Source = CandidateSource.Direct
        });
        _context.SaveChanges();

        var globalResult = await _service.ApplyAsync(ValidDto(_openVacancyId, email));

        // Scenario 2: application already exists for this vacancy.
        var candidate = await _context.Candidates.SingleAsync(x => x.Email == email);
        _context.JobApplications.Add(new JobApplication
        {
            JobVacancyId = _openVacancyId,
            CandidateId = candidate.Id,
            Status = ApplicationStatus.Submitted,
            AppliedOn = DateTime.UtcNow
        });
        _context.SaveChanges();

        var duplicateResult = await _service.ApplyAsync(ValidDto(_openVacancyId, email));

        Assert.False(globalResult.Success);
        Assert.False(duplicateResult.Success);
        Assert.Equal(globalResult.Message, duplicateResult.Message);
        Assert.DoesNotContain("for this job vacancy", globalResult.Message);
        Assert.Equal(1, await _context.JobApplications.CountAsync());
    }

    [Fact]
    public async Task ApplyAsync_DuplicateEmailForVacancy_ReturnsControlledConflict()
    {
        var candidate = new Candidate
        {
            FullName = "Repeat Applicant",
            Email = "repeat@example.com",
            Source = CandidateSource.CompanyWebsite
        };
        _context.Candidates.Add(candidate);
        _context.SaveChanges();

        _context.JobApplications.Add(new JobApplication
        {
            JobVacancyId = _openVacancyId,
            CandidateId = candidate.Id,
            Status = ApplicationStatus.Submitted,
            AppliedOn = DateTime.UtcNow
        });
        _context.SaveChanges();

        var result = await _service.ApplyAsync(ValidDto(_openVacancyId, "repeat@example.com"));

        Assert.False(result.Success);
        Assert.Equal(
            "An application with this email already exists. Please contact HR if you need to update your application.",
            result.Message);
    }

    [Fact]
    public async Task ApplyAsync_Success_ReturnsReference_AndCreatesCandidateWithCvMetadata()
    {
        var dto = ValidDto(_openVacancyId);

        var result = await _service.ApplyAsync(dto);

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(FixedReferenceGenerator.Reference, result.Data!.ApplicationReference);
        Assert.Equal("OPEN", result.Data.VacancyCode);
        Assert.Equal("OPEN", result.Data.VacancyTitleEn);

        var candidate = await _context.Candidates.SingleAsync();
        Assert.Equal(CandidateSource.CompanyWebsite, candidate.Source);
        Assert.Equal("applicant@example.com", candidate.Email);
        Assert.Equal("cv.pdf", candidate.ResumeFileName);
        Assert.Equal(
            "Recruitment/ApplicantCv/aabbccddeeff00112233445566778899.pdf",
            candidate.ResumeStoredFileName);
        Assert.Equal("application/pdf", candidate.ResumeContentType);
        Assert.True(candidate.ResumeFileSize > 0);

        var application = await _context.JobApplications.SingleAsync();
        Assert.Equal(ApplicationStatus.Submitted, application.Status);
        Assert.Equal(FixedReferenceGenerator.Reference, application.Reference);
        Assert.Equal(candidate.Id, application.CandidateId);

        var history = await _context.ApplicationHistories.SingleAsync();
        Assert.Equal(ApplicationHistoryAction.Created, history.Action);
        Assert.Equal(ApplicationStatus.Submitted, history.ToStatus);
        Assert.Null(history.ActorUserId);

        Assert.Single(_storage.SavedFiles);
        Assert.Equal("Recruitment/ApplicantCv", _storage.SavedFiles[0].Folder);
        Assert.Empty(_storage.DeletedFiles);
        Assert.Single(_audit.LoggedEntries);

        Assert.Null(result.Data.GetType().GetProperty("Id"));
    }

    [Fact]
    public async Task ApplyAsync_Success_DoesNotReturnInternalIdentifiers()
    {
        var result = await _service.ApplyAsync(ValidDto(_openVacancyId));

        Assert.True(result.Success);

        var propertyNames = result.Data!
            .GetType()
            .GetProperties()
            .Select(p => p.Name)
            .ToList();

        Assert.DoesNotContain("Id", propertyNames);
        Assert.DoesNotContain("CandidateId", propertyNames);
        Assert.DoesNotContain("JobVacancyId", propertyNames);
        Assert.DoesNotContain("FilePath", propertyNames);
        Assert.DoesNotContain("ResumeStoredFileName", propertyNames);
        Assert.Equal(
            new[] { "ApplicationReference", "AppliedOn", "VacancyCode", "VacancyTitleEn" },
            propertyNames.OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task ApplyAsync_AssignedRecipients_NotifiesOnlyVacancyAssignees_WithPersistedEntityId()
    {
        var managerEmployeeId = AddEmployeeWithUser("manager", "user-manager");
        var recruiterEmployeeId = AddEmployeeWithUser("recruiter", "user-recruiter");
        SetDepartmentManager(managerEmployeeId);
        SetOpenVacancyRecruiter(recruiterEmployeeId);

        var applicationsAtNotify = 0;
        int? applicationIdAtNotify = null;
        _notifications.OnCreate = dto =>
        {
            applicationsAtNotify = _context.JobApplications.Count();
            applicationIdAtNotify = dto.EntityId;
        };

        var result = await _service.ApplyAsync(ValidDto(_openVacancyId));

        Assert.True(result.Success);

        var application = await _context.JobApplications.SingleAsync();
        Assert.True(application.Id > 0);
        Assert.Equal(1, applicationsAtNotify);
        Assert.Equal(application.Id, applicationIdAtNotify);

        var notification = Assert.Single(_notifications.Created);
        Assert.Equal("user-recruiter", notification.RecipientUserId);
        Assert.NotEqual("user-manager", notification.RecipientUserId);
        Assert.Equal("JobApplication", notification.EntityType);
        Assert.Equal(application.Id, notification.EntityId);
        Assert.Equal("Recruitment", notification.Module);
        Assert.Equal("New Job Application Received", notification.Title);
        Assert.Contains("'OPEN'", notification.Message);
        Assert.Empty(_storage.DeletedFiles);
        Assert.DoesNotContain(_logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task ApplyAsync_NoAssignees_FallbackNotifiesOnlyDepartmentManager()
    {
        var managerEmployeeId = AddEmployeeWithUser("manager", "user-manager");
        AddEmployeeWithUser("other", "user-other");
        SetDepartmentManager(managerEmployeeId);

        var result = await _service.ApplyAsync(ValidDto(_openVacancyId));

        Assert.True(result.Success);

        var application = await _context.JobApplications.SingleAsync();

        var notification = Assert.Single(_notifications.Created);
        Assert.Equal("user-manager", notification.RecipientUserId);
        Assert.Equal("JobApplication", notification.EntityType);
        Assert.Equal(application.Id, notification.EntityId);
        Assert.Equal("Recruitment", notification.Module);
        Assert.Empty(_storage.DeletedFiles);
        Assert.DoesNotContain(_logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task ApplyAsync_NotificationFailure_KeepsApplication_Succeeds_NoFileDeletion_ErrorLogged()
    {
        var recruiterEmployeeId = AddEmployeeWithUser("recruiter", "user-recruiter");
        SetOpenVacancyRecruiter(recruiterEmployeeId);
        _notifications.ExceptionToThrow =
            new InvalidOperationException("simulated notification failure");

        var result = await _service.ApplyAsync(ValidDto(_openVacancyId));

        Assert.True(result.Success);
        Assert.Equal(1, await _context.JobApplications.CountAsync());
        Assert.Single(_storage.SavedFiles);
        Assert.Empty(_storage.DeletedFiles);
        Assert.Contains(
            _logger.Entries,
            e => e.Level == LogLevel.Error &&
                 e.Exception is InvalidOperationException);
        Assert.DoesNotContain(
            _logger.Entries,
            e => e.Message.Contains("applicant@example.com") ||
                 e.Message.Contains("Test Applicant"));

        var retry = await _service.ApplyAsync(ValidDto(_openVacancyId));

        Assert.False(retry.Success);
        Assert.Equal(
            "An application with this email already exists. Please contact HR if you need to update your application.",
            retry.Message);
        Assert.Equal(1, await _context.JobApplications.CountAsync());
        Assert.Empty(_storage.DeletedFiles);
    }

    [Fact]
    public async Task ApplyAsync_NotificationRejected_LogsWarning_AndSucceeds()
    {
        var recruiterEmployeeId = AddEmployeeWithUser("recruiter", "user-recruiter");
        SetOpenVacancyRecruiter(recruiterEmployeeId);
        _notifications.FailureMessage = "rejected by notification policy";

        var result = await _service.ApplyAsync(ValidDto(_openVacancyId));

        Assert.True(result.Success);
        Assert.Equal(1, await _context.JobApplications.CountAsync());
        Assert.Empty(_notifications.Created);
        Assert.Empty(_storage.DeletedFiles);
        Assert.Contains(
            _logger.Entries,
            e => e.Level == LogLevel.Warning &&
                 e.Message.Contains("rejected"));
    }

    [Fact]
    public async Task ApplyAsync_NoResolvableRecipient_SucceedsWithoutNotificationAndLogsWarning()
    {
        var result = await _service.ApplyAsync(ValidDto(_openVacancyId));

        Assert.True(result.Success);
        Assert.Equal(1, await _context.JobApplications.CountAsync());
        Assert.Empty(_notifications.Created);
        Assert.Single(_storage.SavedFiles);
        Assert.Empty(_storage.DeletedFiles);
        Assert.Contains(
            _logger.Entries,
            e => e.Level == LogLevel.Warning &&
                 e.Message.Contains("No in-app notification recipient resolved"));
    }
}
