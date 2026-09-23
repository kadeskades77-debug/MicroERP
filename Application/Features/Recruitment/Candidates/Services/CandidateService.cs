using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Recruitment.Candidates.DTOs;
using MicroERP.Application.Features.Recruitment.Candidates.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Recruitment;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Recruitment.Candidates.Services;

public class CandidateService : ICandidateService
{
    private readonly IApplicationDbContext _context;
    private readonly ICandidateQueries _candidateQueries;
    private readonly IAuditService _auditService;

    public CandidateService(
        IApplicationDbContext context,
        ICandidateQueries candidateQueries,
        IAuditService auditService)
    {
        _context = context;
        _candidateQueries = candidateQueries;
        _auditService = auditService;
    }

    public async Task<Result<CandidateDto>> CreateAsync(
        CreateCandidateDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dto.FullName))
            {
                return Result<CandidateDto>.Failure(
                    "Full name is required.");
            }

            var email = NormalizeEmail(dto.Email);
            var phone = NormalizeOptional(dto.Phone);

            if (email is null && phone is null)
            {
                return Result<CandidateDto>.Failure(
                    "At least one of email or phone is required.");
            }

            if (email is not null &&
                await _candidateQueries.EmailExistsAsync(
                    email,
                    null,
                    cancellationToken))
            {
                return Result<CandidateDto>.Failure(
                    "Candidate with this email already exists.");
            }

            if (!Enum.IsDefined(dto.Source))
            {
                return Result<CandidateDto>.Failure(
                    "Invalid candidate source.");
            }

            if (dto.YearsOfExperience < 0 ||
                dto.YearsOfExperience > 100)
            {
                return Result<CandidateDto>.Failure(
                    "Years of experience must be between 0 and 100.");
            }

            if (dto.ExpectedSalary.HasValue &&
                dto.ExpectedSalary.Value < 0)
            {
                return Result<CandidateDto>.Failure(
                    "Expected salary cannot be negative.");
            }

            if (!IsValidUrl(dto.LinkedinUrl))
            {
                return Result<CandidateDto>.Failure(
                    "LinkedIn URL is not valid.");
            }

            if (!IsValidUrl(dto.PortfolioUrl))
            {
                return Result<CandidateDto>.Failure(
                    "Portfolio URL is not valid.");
            }

            var candidate = new Candidate
            {
                FullName = dto.FullName.Trim(),
                Email = email,
                Phone = phone,
                Source = dto.Source,
                CurrentTitle = NormalizeOptional(dto.CurrentTitle),
                YearsOfExperience = dto.YearsOfExperience,
                ExpectedSalary = dto.ExpectedSalary,
                LinkedinUrl = NormalizeOptional(dto.LinkedinUrl),
                PortfolioUrl = NormalizeOptional(dto.PortfolioUrl),
                Notes = NormalizeOptional(dto.Notes)
            };

            _context.Candidates.Add(candidate);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Create,
                nameof(Candidate),
                candidate.Id.ToString(),
                null,
                new
                {
                    candidate.FullName,
                    candidate.Email,
                    candidate.Phone,
                    candidate.Source,
                    candidate.CurrentTitle,
                    candidate.YearsOfExperience,
                    candidate.ExpectedSalary,
                    candidate.LinkedinUrl,
                    candidate.PortfolioUrl,
                    candidate.Notes,
                    candidate.IsActive
                },
                cancellationToken);

            return Result<CandidateDto>.Succeeded(
                ToDto(candidate),
                "Candidate created successfully.");
        }
        catch (Exception)
        {
            return Result<CandidateDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result<CandidateDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var candidate =
                await _candidateQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (candidate is null)
                return Result<CandidateDto>.Failure(
                    "Candidate not found.");

            return Result<CandidateDto>.Succeeded(
                ToDto(candidate));
        }
        catch (Exception)
        {
            return Result<CandidateDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<
        Result<PagedResult<CandidateListDto>>> GetAllAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var paged =
                await _candidateQueries.GetPagedAsync(
                    search,
                    pageNumber,
                    pageSize,
                    cancellationToken);

            var items =
                paged.Items
                    .Select(ToListDto)
                    .ToList();

            return Result<PagedResult<CandidateListDto>>
                .Succeeded(
                    new PagedResult<CandidateListDto>(
                        items,
                        paged.TotalCount,
                        paged.PageNumber,
                        paged.PageSize));
        }
        catch (Exception)
        {
            return Result<PagedResult<CandidateListDto>>
                .Failure("An unexpected error occurred.");
        }
    }

    public async Task<
        Result<PagedResult<CandidateListDto>>> GetDeletedAsync(
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var paged =
                await _candidateQueries
                    .GetDeletedPagedAsync(
                        search,
                        pageNumber,
                        pageSize,
                        cancellationToken);

            var items =
                paged.Items
                    .Select(ToListDto)
                    .ToList();

            return Result<PagedResult<CandidateListDto>>
                .Succeeded(
                    new PagedResult<CandidateListDto>(
                        items,
                        paged.TotalCount,
                        paged.PageNumber,
                        paged.PageSize));
        }
        catch (Exception)
        {
            return Result<PagedResult<CandidateListDto>>
                .Failure("An unexpected error occurred.");
        }
    }

    public async Task<Result> UpdateAsync(
        int id,
        UpdateCandidateDto dto,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var candidate =
                await _candidateQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (candidate is null)
                return Result.Failure(
                    "Candidate not found.");

            if (dto.FullName is not null &&
                string.IsNullOrWhiteSpace(dto.FullName))
            {
                return Result.Failure(
                    "Full name is required.");
            }

            var email = dto.Email is not null
                ? NormalizeEmail(dto.Email)
                : candidate.Email;

            var phone = dto.Phone is not null
                ? NormalizeOptional(dto.Phone)
                : candidate.Phone;

            if (string.IsNullOrWhiteSpace(email) &&
                string.IsNullOrWhiteSpace(phone))
            {
                return Result.Failure(
                    "At least one of email or phone is required.");
            }

            email = NormalizeEmail(email);

            if (email is not null &&
                await _candidateQueries.EmailExistsAsync(
                    email,
                    id,
                    cancellationToken))
            {
                return Result.Failure(
                    "Candidate with this email already exists.");
            }

            if (dto.Source.HasValue &&
                !Enum.IsDefined(dto.Source.Value))
            {
                return Result.Failure(
                    "Invalid candidate source.");
            }

            if (dto.YearsOfExperience.HasValue &&
                (dto.YearsOfExperience.Value < 0 ||
                 dto.YearsOfExperience.Value > 100))
            {
                return Result.Failure(
                    "Years of experience must be between 0 and 100.");
            }

            if (dto.ExpectedSalary.HasValue &&
                dto.ExpectedSalary.Value < 0)
            {
                return Result.Failure(
                    "Expected salary cannot be negative.");
            }

            if (dto.LinkedinUrl is not null &&
                !IsValidUrl(dto.LinkedinUrl))
            {
                return Result.Failure(
                    "LinkedIn URL is not valid.");
            }

            if (dto.PortfolioUrl is not null &&
                !IsValidUrl(dto.PortfolioUrl))
            {
                return Result.Failure(
                    "Portfolio URL is not valid.");
            }

            var oldValues = new
            {
                candidate.FullName,
                candidate.Email,
                candidate.Phone,
                candidate.Source,
                candidate.CurrentTitle,
                candidate.YearsOfExperience,
                candidate.ExpectedSalary,
                candidate.LinkedinUrl,
                candidate.PortfolioUrl,
                candidate.Notes
            };

            if (dto.FullName is not null)
                candidate.FullName = dto.FullName.Trim();

            if (dto.Email is not null)
                candidate.Email = email;

            if (dto.Phone is not null)
                candidate.Phone = phone;

            if (dto.Source.HasValue)
                candidate.Source = dto.Source.Value;

            if (dto.CurrentTitle is not null)
                candidate.CurrentTitle =
                    NormalizeOptional(dto.CurrentTitle);

            if (dto.YearsOfExperience.HasValue)
                candidate.YearsOfExperience =
                    dto.YearsOfExperience.Value;

            if (dto.ExpectedSalary.HasValue)
                candidate.ExpectedSalary = dto.ExpectedSalary;

            if (dto.LinkedinUrl is not null)
                candidate.LinkedinUrl =
                    NormalizeOptional(dto.LinkedinUrl);

            if (dto.PortfolioUrl is not null)
                candidate.PortfolioUrl =
                    NormalizeOptional(dto.PortfolioUrl);

            if (dto.Notes is not null)
                candidate.Notes = NormalizeOptional(dto.Notes);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Update,
                nameof(Candidate),
                candidate.Id.ToString(),
                oldValues,
                new
                {
                    candidate.FullName,
                    candidate.Email,
                    candidate.Phone,
                    candidate.Source,
                    candidate.CurrentTitle,
                    candidate.YearsOfExperience,
                    candidate.ExpectedSalary,
                    candidate.LinkedinUrl,
                    candidate.PortfolioUrl,
                    candidate.Notes
                },
                cancellationToken);

            return Result.Succeeded(
                "Candidate updated successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> DeleteAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var candidate =
                await _candidateQueries.GetByIdAsync(
                    id,
                    cancellationToken);

            if (candidate is null)
                return Result.Failure(
                    "Candidate not found.");

            if (await _candidateQueries
                    .HasNonTerminalApplicationAsync(
                        id,
                        cancellationToken))
            {
                return Result.Failure(
                    "Candidate cannot be deleted while having non-terminal job applications.");
            }

            var oldValues = new
            {
                candidate.IsActive,
                candidate.IsDeleted
            };

            candidate.IsDeleted = true;
            candidate.IsActive = false;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Delete,
                nameof(Candidate),
                candidate.Id.ToString(),
                oldValues,
                new
                {
                    candidate.IsActive,
                    candidate.IsDeleted
                },
                cancellationToken);

            return Result.Succeeded(
                "Candidate deleted successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    public async Task<Result> RestoreAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var candidate =
                await _context.Candidates
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(
                        x => x.Id == id,
                        cancellationToken);

            if (candidate is null)
                return Result.Failure(
                    "Candidate not found.");

            if (!candidate.IsDeleted)
                return Result.Failure(
                    "Candidate is not deleted.");

            var oldValues = new
            {
                candidate.IsActive,
                candidate.IsDeleted
            };

            candidate.IsDeleted = false;
            candidate.IsActive = true;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                AuditActions.Restore,
                nameof(Candidate),
                candidate.Id.ToString(),
                oldValues,
                new
                {
                    candidate.IsActive,
                    candidate.IsDeleted
                },
                cancellationToken);

            return Result.Succeeded(
                "Candidate restored successfully.");
        }
        catch (Exception)
        {
            return Result.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Helpers
    // =========================================================

    private static string? NormalizeEmail(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim().ToLower();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private static bool IsValidUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        return Uri.TryCreate(
                   value.Trim(),
                   UriKind.Absolute,
                   out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp ||
                uri.Scheme == Uri.UriSchemeHttps);
    }

    private static CandidateDto ToDto(Candidate candidate)
    {
        return new CandidateDto
        {
            Id = candidate.Id,
            FullName = candidate.FullName,
            Email = candidate.Email,
            Phone = candidate.Phone,
            Source = candidate.Source,
            CurrentTitle = candidate.CurrentTitle,
            YearsOfExperience = candidate.YearsOfExperience,
            ExpectedSalary = candidate.ExpectedSalary,
            LinkedinUrl = candidate.LinkedinUrl,
            PortfolioUrl = candidate.PortfolioUrl,
            Notes = candidate.Notes,
            UserId = candidate.UserId,
            ResumeFileName = candidate.ResumeFileName,
            ResumeContentType = candidate.ResumeContentType,
            ResumeFileSize = candidate.ResumeFileSize,
            IsActive = candidate.IsActive
        };
    }

    private static CandidateListDto ToListDto(
        Candidate candidate)
    {
        return new CandidateListDto
        {
            Id = candidate.Id,
            FullName = candidate.FullName,
            Email = candidate.Email,
            Phone = candidate.Phone,
            Source = candidate.Source,
            CurrentTitle = candidate.CurrentTitle,
            YearsOfExperience = candidate.YearsOfExperience,
            IsActive = candidate.IsActive
        };
    }
}
