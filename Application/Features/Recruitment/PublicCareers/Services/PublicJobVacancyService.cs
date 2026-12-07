using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Recruitment.PublicCareers.DTOs;
using MicroERP.Application.Features.Recruitment.PublicCareers.Interfaces;
using MicroERP.Domin.Entities.Recruitment;

namespace MicroERP.Application.Features.Recruitment.PublicCareers.Services;

public class PublicJobVacancyService : IPublicJobVacancyService
{
    private readonly IPublicJobVacancyQueries _publicJobVacancyQueries;

    public PublicJobVacancyService(
        IPublicJobVacancyQueries publicJobVacancyQueries)
    {
        _publicJobVacancyQueries = publicJobVacancyQueries;
    }

    // =========================================================
    // Get Published Vacancies
    // =========================================================

    public async Task<Result<PagedResult<PublicJobVacancyListDto>>> GetPublishedVacanciesAsync(
        string? search,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var pagedResult =
                await _publicJobVacancyQueries.GetPublishedPagedAsync(
                    search,
                    pageNumber,
                    pageSize,
                    cancellationToken);

            var items =
                pagedResult.Items
                    .Select(ToListDto)
                    .ToList();

            var result = new PagedResult<PublicJobVacancyListDto>(
                items,
                pagedResult.TotalCount,
                pagedResult.PageNumber,
                pagedResult.PageSize);

            return Result<PagedResult<PublicJobVacancyListDto>>.Succeeded(
                result,
                "Published vacancies retrieved successfully.");
        }
        catch (Exception)
        {
            return Result<PagedResult<PublicJobVacancyListDto>>.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Get Published Vacancy By Id
    // =========================================================

    public async Task<Result<PublicJobVacancyDetailDto>> GetPublishedVacancyAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (id <= 0)
            {
                return Result<PublicJobVacancyDetailDto>.Failure(
                    "Invalid job vacancy ID.");
            }

            var vacancy =
                await _publicJobVacancyQueries.GetPublishedByIdAsync(
                    id,
                    cancellationToken);

            if (vacancy is null)
            {
                return Result<PublicJobVacancyDetailDto>.Failure(
                    "Job vacancy not found.");
            }

            return Result<PublicJobVacancyDetailDto>.Succeeded(
                ToDetailDto(vacancy),
                "Job vacancy retrieved successfully.");
        }
        catch (Exception)
        {
            return Result<PublicJobVacancyDetailDto>.Failure(
                "An unexpected error occurred.");
        }
    }

    // =========================================================
    // Mapping
    // =========================================================

    private static PublicJobVacancyListDto ToListDto(
        JobVacancy vacancy)
    {
        return new PublicJobVacancyListDto
        {
            Id = vacancy.Id,
            Code = vacancy.Code,
            TitleAr = vacancy.TitleAr,
            TitleEn = vacancy.TitleEn,
            EmploymentType = vacancy.EmploymentType,
            NumberOfOpenings = vacancy.NumberOfOpenings,
            DepartmentName =
                vacancy.Department?.NameEn,
            PositionName =
                vacancy.Position?.NameEn,
            Location = vacancy.Location,
            PublishedOn = vacancy.PublishedOn,
            ExpiresOn = vacancy.ExpiresOn
        };
    }

    private static PublicJobVacancyDetailDto ToDetailDto(
        JobVacancy vacancy)
    {
        return new PublicJobVacancyDetailDto
        {
            Id = vacancy.Id,
            Code = vacancy.Code,
            TitleAr = vacancy.TitleAr,
            TitleEn = vacancy.TitleEn,
            DescriptionAr = vacancy.DescriptionAr,
            DescriptionEn = vacancy.DescriptionEn,
            Requirements = vacancy.Requirements,
            DepartmentName =
                vacancy.Department?.NameEn,
            PositionName =
                vacancy.Position?.NameEn,
            EmploymentType = vacancy.EmploymentType,
            NumberOfOpenings = vacancy.NumberOfOpenings,
            Location = vacancy.Location,
            PublishedOn = vacancy.PublishedOn,
            ExpiresOn = vacancy.ExpiresOn
        };
    }
}
