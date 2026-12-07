using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Ticketing.DTOs;
using MicroERP.Application.Features.Ticketing.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Ticketing;

using Microsoft.EntityFrameworkCore;

namespace MicroERP.Application.Features.Ticketing.Services;

public class TicketCategoryService : ITicketCategoryService
{
    private readonly IApplicationDbContext _context;
    private readonly IAuditService _auditService;
    private readonly IValidator<CreateTicketCategoryDto> _createCategoryValidator;
    private readonly IValidator<UpdateTicketCategoryDto> _updateCategoryValidator;

    public TicketCategoryService(
        IApplicationDbContext context,
        IAuditService auditService,
        IValidator<CreateTicketCategoryDto> createCategoryValidator,
        IValidator<UpdateTicketCategoryDto> updateCategoryValidator)
    {
        _context = context;
        _auditService = auditService;
        _createCategoryValidator = createCategoryValidator;
        _updateCategoryValidator = updateCategoryValidator;
    }

    // =========================================================
    // Create
    // =========================================================

    public async Task<Result<TicketCategoryDto>> CreateAsync(
        CreateTicketCategoryDto dto,
        CancellationToken ct = default)
    {
        // =====================================================
        // Validate
        // =====================================================

        if (dto is null)
        {
            return Result<TicketCategoryDto>.Failure(
                "Request is required.");
        }

        var createValidation =
            await _createCategoryValidator.ValidateAsync(dto, ct);

        if (!createValidation.IsValid)
        {
            return Result<TicketCategoryDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    createValidation.Errors.Select(x => x.ErrorMessage)));
        }

        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            return Result<TicketCategoryDto>.Failure(
                "Category name is required.");
        }

        var name = dto.Name.Trim();

        // =====================================================
        // Check Duplicate
        // =====================================================

        var exists =
            await _context.TicketCategories
                .AsNoTracking()
                .AnyAsync(
                    x => x.Name == name,
                    ct);

        if (exists)
        {
            return Result<TicketCategoryDto>.Failure(
                "A ticket category with this name already exists.");
        }

        // =====================================================
        // Create
        // =====================================================

        var category = new TicketCategory
        {
            Name = name,

            Description =
                string.IsNullOrWhiteSpace(dto.Description)
                    ? null
                    : dto.Description.Trim()
        };

        await _context.TicketCategories.AddAsync(
            category,
            ct);

        await _context.SaveChangesAsync(ct);

        // =====================================================
        // Audit
        // =====================================================

        await TryLogAuditAsync(
            AuditActions.Create,
            nameof(TicketCategory),
            category.Id.ToString(),
            null,
            new
            {
                category.Name,
                category.Description
            },
            ct);

        // =====================================================
        // Result
        // =====================================================

        return Result<TicketCategoryDto>.Succeeded(
            MapToDto(category),
            "Ticket category created successfully.");
    }

    // =========================================================
    // Get By Id
    // =========================================================

    public async Task<Result<TicketCategoryDto>> GetByIdAsync(int id,
        CancellationToken ct = default)
    {
        if (id <= 0)
        {
            return Result<TicketCategoryDto>.Failure(
                "Invalid category ID.");
        }

        var category =
            await _context.TicketCategories
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (category is null)
        {
            return Result<TicketCategoryDto>.Failure(
                "Ticket category not found.");
        }

        return Result<TicketCategoryDto>.Succeeded(
            MapToDto(category));
    }

    // =========================================================
    // Get All
    // =========================================================

    public async Task<Result<List<TicketCategoryDto>>> GetAllAsync(
        CancellationToken ct = default)
    {
        var categories =
            await _context.TicketCategories
                .AsNoTracking()
                .OrderBy(x => x.Name)
                .Select(
                    x => new TicketCategoryDto
                    {
                        Id = x.Id,
                        Name = x.Name,
                        Description = x.Description,
                        IsActive = x.IsActive
                    })
                .ToListAsync(ct);

        return Result<List<TicketCategoryDto>>.Succeeded(
            categories);
    }

    // =========================================================
    // Update - Partial Update
    // =========================================================

    public async Task<Result<TicketCategoryDto>> UpdateAsync(
        int id,
        UpdateTicketCategoryDto dto,
        CancellationToken ct = default)
    {
        if (id <= 0)
        {
            return Result<TicketCategoryDto>.Failure(
                "Invalid category ID.");
        }

        if (dto is null)
        {
            return Result<TicketCategoryDto>.Failure(
                "Request is required.");
        }

        var updateValidation =
            await _updateCategoryValidator.ValidateAsync(dto, ct);

        if (!updateValidation.IsValid)
        {
            return Result<TicketCategoryDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    updateValidation.Errors.Select(x => x.ErrorMessage)));
        }

        // =====================================================
        // Get Entity
        // =====================================================

        var category =
            await _context.TicketCategories
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (category is null)
        {
            return Result<TicketCategoryDto>.Failure(
                "Ticket category not found.");
        }

        // =====================================================
        // Old Values
        // =====================================================

        var oldValues = new
        {
            category.Name,
            category.Description,
            category.IsActive
        };

        // =====================================================
        // Partial Update - Name
        // =====================================================

        if (dto.Name is not null)
        {
            var name = dto.Name.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                return Result<TicketCategoryDto>.Failure(
                    "Category name cannot be empty.");
            }

            var duplicate =
                await _context.TicketCategories
                    .AsNoTracking()
                    .AnyAsync(
                        x =>
                            x.Id != id &&
                            x.Name == name,
                        ct);

            if (duplicate)
            {
                return Result<TicketCategoryDto>.Failure(
                    "A ticket category with this name already exists.");
            }

            category.Name = name;
        }

        // =====================================================
        // Partial Update - Description
        // =====================================================

        if (dto.Description is not null)
        {
            category.Description =
                string.IsNullOrWhiteSpace(dto.Description)
                    ? null
                    : dto.Description.Trim();
        }

        // =====================================================
        // Partial Update - IsActive
        // =====================================================

        if (dto.IsActive.HasValue)
        {
            category.IsActive = dto.IsActive.Value;
        }

        // =====================================================
        // Save
        // =====================================================

        await _context.SaveChangesAsync(ct);

        // =====================================================
        // New Values
        // =====================================================

        var newValues = new
        {
            category.Name,
            category.Description,
            category.IsActive
        };

        // =====================================================
        // Audit
        // =====================================================

        await TryLogAuditAsync(
            AuditActions.Update,
            nameof(TicketCategory),
            category.Id.ToString(),
            oldValues,
            newValues,
            ct);

        // =====================================================
        // Result
        // =====================================================

        return Result<TicketCategoryDto>.Succeeded(
            MapToDto(category),
            "Ticket category updated successfully.");
    }

    // =========================================================
    // Delete - Soft Delete
    // =========================================================

    public async Task<Result> DeleteAsync(
        int id,
        CancellationToken ct = default)
    {
        if (id <= 0)
        {
            return Result.Failure(
                "Invalid category ID.");
        }

        // =====================================================
        // Get Entity
        // =====================================================

        var category =
            await _context.TicketCategories
                .FirstOrDefaultAsync(
                    x => x.Id == id,
                    ct);

        if (category is null)
        {
            return Result.Failure(
                "Ticket category not found.");
        }

        // =====================================================
        // Check Ticket Usage
        // =====================================================

        var hasTickets =
            await _context.Tickets
                .AsNoTracking()
                .AnyAsync(
                    x => x.CategoryId == id,
                    ct);

        if (hasTickets)
        {
            return Result.Failure(
                "This category cannot be deleted because it is used by existing tickets.");
        }

        // =====================================================
        // Old Values
        // =====================================================

        var oldValues = new
        {
            category.Name,
            category.Description,
            category.IsActive
        };

        // =====================================================
        // Soft Delete
        // =====================================================

        category.IsDeleted = true;
        category.IsActive = false;

        await _context.SaveChangesAsync(ct);

        // =====================================================
        // Audit
        // =====================================================

        await TryLogAuditAsync(
            AuditActions.Delete,
            nameof(TicketCategory),
            category.Id.ToString(),
            oldValues,
            new
            {
                category.Name,
                category.Description,
                category.IsActive,
                category.IsDeleted
            },
            ct);

        // =====================================================
        // Result
        // =====================================================

        return Result.Succeeded(
            "Ticket category deleted successfully.");
    }

    // =========================================================
    // Mapping
    // =========================================================

    private static TicketCategoryDto MapToDto(
        TicketCategory category)
    {
        return new TicketCategoryDto
        {
            Id = category.Id,
            Name = category.Name,
            Description = category.Description,
            IsActive = category.IsActive
        };
    }

    // =========================================================
    // Audit (best effort)
    // =========================================================

    // The business operation is already committed before audit is written,
    // so an audit write failure must not turn a successful operation into
    // an error response (same best-effort pattern as notification helpers).
    private async Task TryLogAuditAsync(
        string action,
        string entityName,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        CancellationToken ct = default)
    {
        try
        {
            await _auditService.LogAsync(
                action,
                entityName,
                entityId,
                oldValues,
                newValues,
                ct);
        }
        catch
        {
            // Audit failure must not affect the ticket operation.
        }
    }
}

