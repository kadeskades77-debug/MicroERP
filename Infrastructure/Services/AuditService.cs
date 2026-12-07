using System.Text.Json;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Common.Utils;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Domain.Audit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Infrastructure.Services;

public class AuditService : IAuditService
{
    private readonly IApplicationDbContext _context;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ICurrentUserService _currentUser;

    public AuditService(
        IApplicationDbContext context,
        IHttpContextAccessor httpContextAccessor,
        ICurrentUserService currentUser)
    {
        _context = context;
        _httpContextAccessor = httpContextAccessor;
        _currentUser = currentUser;
    }


    //================ GET ALL =================

    public async Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
        AuditLogFilterDto dto)
    {
        var query = _context.AuditLogs
            .AsNoTracking()
            .AsQueryable();


        if (!string.IsNullOrWhiteSpace(dto.UserId))
        {
            query = query.Where(x =>
                x.UserId == dto.UserId);
        }


        if (!string.IsNullOrWhiteSpace(dto.Action))
        {
            query = query.Where(x =>
                x.Action == dto.Action);
        }


        if (!string.IsNullOrWhiteSpace(dto.EntityName))
        {
            query = query.Where(x =>
                x.EntityName == dto.EntityName);
        }


        if (!string.IsNullOrWhiteSpace(dto.EntityId))
        {
            query = query.Where(x =>
                x.EntityId == dto.EntityId);
        }


        if (dto.FromDate.HasValue)
        {
            query = query.Where(x =>
                x.CreatedOn >= dto.FromDate.Value);
        }


        if (dto.ToDate.HasValue)
        {
            query = query.Where(x =>
                x.CreatedOn <= dto.ToDate.Value);
        }


        var totalCount = await query.CountAsync();


        var data = await query
            .OrderByDescending(x => x.CreatedOn)
            .Skip((dto.PageNumber - 1) * dto.PageSize)
            .Take(dto.PageSize)
            .Select(x => new AuditLogDto
            {
                Id = x.Id,
                UserId = x.UserId,
                UserName = x.UserName,
                Action = x.Action,
                EntityName = x.EntityName,
                EntityId = x.EntityId,
                CreatedOn = x.CreatedOn
            })
            .ToListAsync();


        return Result<PagedResult<AuditLogDto>>
            .Succeeded(new PagedResult<AuditLogDto>
            {
                Items = data,
                TotalCount = totalCount,
                PageNumber = dto.PageNumber,
                PageSize = dto.PageSize
            });
    }


    //================ GET BY ID =================

    public async Task<Result<AuditLogDetailsDto>> GetByIdAsync(
        int id)
    {
        var audit = await _context.AuditLogs
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new AuditLogDetailsDto
            {
                Id = x.Id,
                UserId = x.UserId,
                UserName = x.UserName,
                Action = x.Action,
                EntityName = x.EntityName,
                EntityId = x.EntityId,
                OldValues = x.OldValues,
                NewValues = x.NewValues,
                IpAddress = x.IpAddress,
                UserAgent = x.UserAgent,
                CreatedOn = x.CreatedOn
            })
            .FirstOrDefaultAsync();


        if (audit is null)
            return Result<AuditLogDetailsDto>
                .Failure("Audit log not found.");


        // Historical audit rows may contain bank identifiers written
        // before redaction was introduced. Redact at read time; the
        // database rows themselves are intentionally left untouched.
        audit.OldValues =
            SensitiveAuditRedactor.RedactJson(audit.OldValues);

        audit.NewValues =
            SensitiveAuditRedactor.RedactJson(audit.NewValues);


        return Result<AuditLogDetailsDto>
            .Succeeded(audit);
    }


    //================ GET BY EMPLOYEE ID =================

    public async Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
        int employeeId,
        int pageNumber = 1,
        int pageSize = 20)
    {
        var employee = await _context.Employees
            .AsNoTracking()
            .Where(x => x.Id == employeeId)
            .Select(x => new { x.Id, x.UserId })
            .FirstOrDefaultAsync();

        if (employee is null)
            return Result<PagedResult<AuditLogDto>>
                .Failure("Employee not found.");

        var employeeIdStr = employeeId.ToString();

        var query = _context.AuditLogs
            .AsNoTracking()
            .Where(x =>
                (x.EntityName == "Employee" && x.EntityId == employeeIdStr) ||
                (x.EntityName == "EmployeeDocument" &&
                    _context.EmployeeDocuments.Any(d =>
                        d.Id.ToString() == x.EntityId &&
                        d.EmployeeId == employeeId)) ||
                (x.EntityName == "EmployeeSalaryComponent" &&
                    _context.EmployeeSalaryComponents.Any(c =>
                        c.Id.ToString() == x.EntityId &&
                        c.EmployeeId == employeeId)) ||
                (x.EntityName == "EmployeeOvertime" &&
                    _context.EmployeeOvertimes.Any(o =>
                        o.Id.ToString() == x.EntityId &&
                        o.EmployeeId == employeeId)) ||
                (x.EntityName == "EmployeeLeave" &&
                    _context.EmployeeLeaves.Any(l =>
                        l.Id.ToString() == x.EntityId &&
                        l.EmployeeId == employeeId)) ||
                (x.EntityName == "LeaveAttachment" &&
                    _context.LeaveAttachments.Any(a =>
                        a.Id.ToString() == x.EntityId &&
                        a.EmployeeLeave != null &&
                        a.EmployeeLeave.EmployeeId == employeeId)) ||
                (x.EntityName == "EmployeeEvaluation" &&
                    _context.EmployeeEvaluations.Any(e =>
                        e.Id.ToString() == x.EntityId &&
                        e.EmployeeId == employeeId)) ||
                (x.EntityName == "EmployeeLoan" &&
                    _context.EmployeeLoans.Any(n =>
                        n.Id.ToString() == x.EntityId &&
                        n.EmployeeId == employeeId)) ||
                (x.EntityName == "EmployeeBankAccount" &&
                    _context.EmployeeBankAccounts.Any(b =>
                        b.Id.ToString() == x.EntityId &&
                        b.EmployeeId == employeeId)) ||
                (x.EntityName == "ApplicationUser" &&
                    x.UserId == employee.UserId &&
                    (x.Action == "ResetPassword" ||
                     x.Action == "Activate" ||
                     x.Action == "Deactivate" ||
                     x.Action == "ChangeEmail" ||
                     x.Action == "ChangeUserName" ||
                     x.Action == "Lock" ||
                     x.Action == "Unlock")));

        var totalCount = await query.CountAsync();

        var data = await query
            .OrderByDescending(x => x.CreatedOn)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AuditLogDto
            {
                Id = x.Id,
                UserId = x.UserId,
                UserName = x.UserName,
                Action = x.Action,
                EntityName = x.EntityName,
                EntityId = x.EntityId,
                CreatedOn = x.CreatedOn
            })
            .ToListAsync();

        return Result<PagedResult<AuditLogDto>>
            .Succeeded(new PagedResult<AuditLogDto>
            {
                Items = data,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            });
    }


    //================ GET BY USER ID =================

    public async Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
        string userId,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var employee = await _context.Employees
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new { x.Id })
            .FirstOrDefaultAsync(cancellationToken);

        if (employee is null)
            return Result<PagedResult<AuditLogDto>>
                .Failure("No employee profile linked to this user.");

        return await GetByEmployeeIdAsync(
            employee.Id, pageNumber, pageSize);
    }


    //================ LOG =================

  
public async Task LogAsync(
    string action,
    string entityName,
    string? entityId = null,
    object? oldValues = null,
    object? newValues = null,
    CancellationToken cancellationToken = default)
    {
        // =========================================================
        // Get HTTP Context
        // =========================================================

        var httpContext =
            _httpContextAccessor.HttpContext;


        // =========================================================
        // Create Audit Log
        // =========================================================

        var audit = new AuditLog
        {
            UserId =
                _currentUser.UserId,

            UserName =
                _currentUser.UserName,

            Action =
                action,

            EntityName =
                entityName,

            EntityId =
                entityId,

            OldValues =
                SensitiveAuditRedactor.SerializeRedacted(oldValues),

            NewValues =
                SensitiveAuditRedactor.SerializeRedacted(newValues),

            IpAddress =
                httpContext?
                    .Connection
                    .RemoteIpAddress?
                    .ToString(),

            UserAgent =
                httpContext?
                    .Request
                    .Headers["User-Agent"]
                    .ToString()
        };


        // =========================================================
        // Add Audit
        // =========================================================

        await _context.AuditLogs.AddAsync(
            audit,
            cancellationToken);


        // =========================================================
        // Save Audit
        // =========================================================

        await _context.SaveChangesAsync(
            cancellationToken);
    }


    // =========================================================
    // LOG BATCH
    // =========================================================

    public async Task LogBatchAsync(
        IReadOnlyCollection<AuditLogEntry> entries,
        CancellationToken cancellationToken = default)
    {
        if (entries is null || entries.Count == 0)
        {
            return;
        }

        var httpContext =
            _httpContextAccessor.HttpContext;

        var userId =
            _currentUser.UserId;

        var userName =
            _currentUser.UserName;

        var ipAddress =
            httpContext?
                .Connection
                .RemoteIpAddress?
                .ToString();

        var userAgent =
            httpContext?
                .Request
                .Headers["User-Agent"]
                .ToString();

        var audits =
            new List<AuditLog>(entries.Count);

        foreach (var entry in entries)
        {
            audits.Add(
                new AuditLog
                {
                    UserId =
                        userId,

                    UserName =
                        userName,

                    Action =
                        entry.Action,

                    EntityName =
                        entry.EntityName,

                    EntityId =
                        entry.EntityId,

                    OldValues =
                        SensitiveAuditRedactor.SerializeRedacted(
                            entry.OldValues),

                    NewValues =
                        SensitiveAuditRedactor.SerializeRedacted(
                            entry.NewValues),

                    IpAddress =
                        ipAddress,

                    UserAgent =
                        userAgent
                });
        }

        await _context.AuditLogs.AddRangeAsync(
            audits,
            cancellationToken);

        await _context.SaveChangesAsync(
            cancellationToken);
    }


}