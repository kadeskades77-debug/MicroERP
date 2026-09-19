using MicroERP.Application.Common.DTOs;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Departments.DTOs;
using MicroERP.Application.Features.Departments.Interfaces;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;

namespace MicroERP.Application.Features.Departments.Services
{
    public class DepartmentService : IDepartmentService
    {
        private readonly IApplicationDbContext _context;
        private readonly IAuditService _auditService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly INotificationService _notificationService;
        private readonly INotificationRecipientResolver _notificationRecipientResolver;

        public DepartmentService(IApplicationDbContext context,
            IAuditService auditService, 
            IUnitOfWork unitOfWork, IDepartmentQueries departmentQueries,
            INotificationService notificationService,
            INotificationRecipientResolver notificationRecipientResolver)
        {
            _context = context;
            _auditService = auditService;
            _unitOfWork = unitOfWork;
            _notificationService = notificationService;
            _notificationRecipientResolver = notificationRecipientResolver;
        }

        public async Task<Result<DepartmentDto>> CreateAsync(
        CreateDepartmentDto dto,
        CancellationToken cancellationToken = default)
        {
            // =========================================================
            // Validate Arabic Name
            // =========================================================

            if (string.IsNullOrWhiteSpace(dto.NameAr))
            {
                return Result<DepartmentDto>.Failure(
                    "Arabic department name is required.");
            }

            // =========================================================
            // Validate English Name
            // =========================================================

            if (string.IsNullOrWhiteSpace(dto.NameEn))
            {
                return Result<DepartmentDto>.Failure(
                    "English department name is required.");
            }

            // =========================================================
            // Check Duplicate Arabic Name
            // =========================================================

            var arabicNameExists =
                await _context.Departments
                    .AnyAsync(
                        x => x.NameAr == dto.NameAr,
                        cancellationToken);

            if (arabicNameExists)
            {
                return Result<DepartmentDto>.Failure(
                    "A department with the same Arabic name already exists.");
            }

            // =========================================================
            // Check Duplicate English Name
            // =========================================================

            var englishNameExists =
                await _context.Departments
                    .AnyAsync(
                        x => x.NameEn == dto.NameEn,
                        cancellationToken);

            if (englishNameExists)
            {
                return Result<DepartmentDto>.Failure(
                    "A department with the same English name already exists.");
            }

            // =========================================================
            // Generate Department Code
            // =========================================================

            var code =
                await GenerateDepartmentCodeAsync();

            // =========================================================
            // Create Department
            // =========================================================

            var department = new Department
            {
                Code = code,
                NameAr = dto.NameAr.Trim(),
                NameEn = dto.NameEn.Trim(),
                IsActive = true,
                HasManager = false
            };

            // =========================================================
            // Save
            // =========================================================

            await _unitOfWork.ExecuteAsync(async () =>
            {
                await _context.Departments.AddAsync(
                    department,
                    cancellationToken);

                await _context.SaveChangesAsync(
                    cancellationToken);

                await _auditService.LogAsync(
                    action: "Create",
                    entityName: nameof(Department),
                    entityId: department.Id.ToString(),
                    oldValues: null,
                    newValues: department,
                    cancellationToken: cancellationToken);
            }, cancellationToken);
            // =========================================================
            // Return DTO
            // =========================================================

            var result = new DepartmentDto
            {
                Id = department.Id,
                Code = department.Code,
                NameAr = department.NameAr,
                NameEn = department.NameEn,
                ManagerEmployeeId = department.ManagerEmployeeId,
                IsActive = department.IsActive,
                HasManager = department.HasManager
            };

            return Result<DepartmentDto>.Succeeded(
                result,
                "Department created successfully.");
        }
        public async Task<Result<List<DepartmentListDto>>> GetAllAsync(
        DepartmentFilterDto filter,
        CancellationToken cancellationToken = default)
        {
            var query =
                _context.Departments
                    .AsNoTracking()
                    .AsQueryable();

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var search = filter.Search.Trim();

                query = query.Where(x =>
                    x.Code.Contains(search) ||
                    x.NameAr.Contains(search) ||
                    x.NameEn.Contains(search));
            }

            if (filter.IsActive.HasValue)
            {
                query = query.Where(x =>
                    x.IsActive == filter.IsActive.Value);
            }

            if (filter.HasManager.HasValue)
            {
                query = query.Where(x =>
                    x.HasManager == filter.HasManager.Value);
            }

            var departments =
                await query
                    .Select(x => new DepartmentListDto
                    {
                        Id = x.Id,
                        Code = x.Code,
                        NameAr = x.NameAr,
                        NameEn = x.NameEn,

                        ManagerName = x.ManagerEmployee != null
                            ? x.ManagerEmployee.User.FullName
                            : null,

                        IsActive = x.IsActive,

                        EmployeeCount = x.Employees.Count(
                            e => !e.IsDeleted)
                    })
                    .OrderBy(x => x.Id)
                    .ToListAsync(cancellationToken);

            return Result<List<DepartmentListDto>>.Succeeded(
                departments);
        }
        public async Task<Result<DepartmentDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default)
        {
            var department =
                await _context.Departments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == id,
                        cancellationToken);

            if (department == null)
            {
                return Result<DepartmentDto>.Failure(
                    "Department not found.");
            }

            var result = new DepartmentDto
            {
                Id = department.Id,
                Code = department.Code,
                NameAr = department.NameAr,
                NameEn = department.NameEn,
                ManagerEmployeeId = department.ManagerEmployeeId,
                IsActive = department.IsActive,
                HasManager = department.HasManager
            };

            return Result<DepartmentDto>.Succeeded(result);
        }
        public async Task<Result> UpdateAsync(int id,
        UpdateDepartmentDto dto,
        CancellationToken cancellationToken = default)
        {
            // =========================================================
            // Get Department
            // =========================================================

            var department =
                await _context.Departments
                    .FirstOrDefaultAsync(
                        x => x.Id == id,
                        cancellationToken);

            if (department == null)
            {
                return Result.Failure(
                    "Department not found.");
            }

            // =========================================================
            // Validate At Least One Property
            // =========================================================

            if (dto.NameAr is null &&
                dto.NameEn is null)
            {
                return Result.Failure(
                    "At least one field must be provided.");
            }

            // =========================================================
            // Validate Arabic Name
            // =========================================================

            if (dto.NameAr is not null &&
                string.IsNullOrWhiteSpace(dto.NameAr))
            {
                return Result.Failure(
                    "Arabic department name cannot be empty.");
            }

            // =========================================================
            // Validate English Name
            // =========================================================

            if (dto.NameEn is not null &&
                string.IsNullOrWhiteSpace(dto.NameEn))
            {
                return Result.Failure(
                    "English department name cannot be empty.");
            }

            // =========================================================
            // Check Duplicate Arabic Name
            // =========================================================

            if (dto.NameAr is not null)
            {
                var arabicNameExists =
                    await _context.Departments
                        .AnyAsync(
                            x => x.Id != id &&
                                 x.NameAr == dto.NameAr,
                            cancellationToken);

                if (arabicNameExists)
                {
                    return Result.Failure(
                        "A department with the same Arabic name already exists.");
                }
            }

            // =========================================================
            // Check Duplicate English Name
            // =========================================================

            if (dto.NameEn is not null)
            {
                var englishNameExists =
                    await _context.Departments
                        .AnyAsync(
                            x => x.Id != id &&
                                 x.NameEn == dto.NameEn,
                            cancellationToken);

                if (englishNameExists)
                {
                    return Result.Failure(
                        "A department with the same English name already exists.");
                }
            }

            // =========================================================
            // Capture Old Values
            // =========================================================

            var oldValues = new
            {
                department.NameAr,
                department.NameEn
            };

            // =========================================================
            // Update
            // =========================================================

            if (dto.NameAr is not null)
            {
                department.NameAr = dto.NameAr.Trim();
            }

            if (dto.NameEn is not null)
            {
                department.NameEn = dto.NameEn.Trim();
            }

            // =========================================================
            // Save + Audit
            // =========================================================

            await _unitOfWork.ExecuteAsync(async () =>
            {
                await _context.SaveChangesAsync(
                    cancellationToken);

                var newValues = new
                {
                    department.NameAr,
                    department.NameEn
                };

                await _auditService.LogAsync(
                    action: "Update",
                    entityName: nameof(Department),
                    entityId: department.Id.ToString(),
                    oldValues: oldValues,
                    newValues: newValues,
                    cancellationToken: cancellationToken);
            }, cancellationToken);

            return Result.Succeeded(
                "Department updated successfully.");
        }
        public async Task<Result<DepartmentDto>> AssignManagerAsync(int id,
         AssignDepartmentManagerDto dto,
         CancellationToken cancellationToken = default)
        {
            // =========================================================
            // Get Department
            // =========================================================

            var department =
                await _context.Departments
                    .FirstOrDefaultAsync(
                        x => x.Id == id,
                        cancellationToken);

            if (department == null)
            {
                return Result<DepartmentDto>.Failure(
                    "Department not found.");
            }

            // =========================================================
            // Validate Target Department is Active
            // =========================================================

            if (!department.IsActive)
            {
                return Result<DepartmentDto>.Failure(
                    "Cannot assign manager to an inactive department.");
            }

            // =========================================================
            // Validate Manager
            // =========================================================

            if (!dto.ManagerEmployeeId.HasValue)
            {
                return Result<DepartmentDto>.Failure(
                    "Manager employee is required.");
            }

            // =========================================================
            // Get Employee
            // =========================================================

            var employee =
                await _context.Employees
                    .Include(x => x.User)
                    .FirstOrDefaultAsync(
                        x => x.Id == dto.ManagerEmployeeId.Value,
                        cancellationToken);

            if (employee == null)
            {
                return Result<DepartmentDto>.Failure(
                    "Manager employee not found.");
            }

            // =========================================================
            // Validate Employee Status
            // =========================================================

            if (employee.Status != EmployeeStatus.Active)
            {
                return Result<DepartmentDto>.Failure(
                    "Only an active employee can be assigned as department manager.");
            }

            // =========================================================
            // Check if Employee is Already Manager of Another Department
            // =========================================================

            var existingManagedDepartment =
                await _context.Departments
                    .FirstOrDefaultAsync(
                        x => x.ManagerEmployeeId == employee.Id,
                        cancellationToken);

            if (existingManagedDepartment != null)
            {
                return Result<DepartmentDto>.Failure(
                    "This employee is already a manager of another department. Use Transfer Manager to move them.");
            }

            // =========================================================
            // Employee is in Same Department → Assign Directly
            // =========================================================

            if (employee.DepartmentId == id)
            {
                var oldValues = new
                {
                    department.ManagerEmployeeId,
                    department.HasManager
                };

                department.ManagerEmployeeId =
                    dto.ManagerEmployeeId.Value;

                department.HasManager = true;

                await _unitOfWork.ExecuteAsync(async () =>
                {
                    await _context.SaveChangesAsync(
                        cancellationToken);

                    var newValues = new
                    {
                        department.ManagerEmployeeId,
                        department.HasManager
                    };

                    await _auditService.LogAsync(
                        action: AuditActions.AssignManager,
                        entityName: nameof(Department),
                        entityId: department.Id.ToString(),
                        oldValues: oldValues,
                        newValues: newValues,
                        cancellationToken: cancellationToken);
                }, cancellationToken);

                // =========================================================
                // Notifications
                // =========================================================

                try
                {
                    var notifiedRecipients =
                        new HashSet<string>(StringComparer.Ordinal);

                    if (!string.IsNullOrWhiteSpace(employee.UserId))
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    employee.UserId,
                                Title =
                                    "Manager Assigned",
                                Message =
                                    $"You have been assigned as manager of {department.NameEn}.",
                                Type =
                                    NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module =
                                    "Department",
                                EntityType =
                                    "Department",
                                EntityId =
                                    department.Id
                            },
                            cancellationToken);

                        notifiedRecipients.Add(employee.UserId);
                    }

                    var adminUserId =
                        await _notificationRecipientResolver
                            .ResolveAdministrativeRecipientAsync(
                                employee.Id,
                                department.Id,
                                cancellationToken);

                    if (!string.IsNullOrWhiteSpace(adminUserId) &&
                        !notifiedRecipients.Contains(adminUserId))
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    adminUserId,
                                Title =
                                    "Manager Assigned",
                                Message =
                                    $"A new manager, {employee.User.FullName}, has been assigned to {department.NameEn}.",
                                Type =
                                    NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module =
                                    "Department",
                                EntityType =
                                    "Department",
                                EntityId =
                                    department.Id
                            },
                            cancellationToken);
                    }
                }
                catch
                {
                    // Notification failure must not affect
                    // the Department operation.
                }

                var result = new DepartmentDto
                {
                    Id = department.Id,
                    Code = department.Code,
                    NameAr = department.NameAr,
                    NameEn = department.NameEn,
                    ManagerEmployeeId = department.ManagerEmployeeId,
                    IsActive = department.IsActive,
                    HasManager = department.HasManager
                };

                return Result<DepartmentDto>.Succeeded(
                    result,
                    "Department manager assigned successfully.");
            }

            // =========================================================
            // Employee is in Different Department → Check Confirmation
            // =========================================================

            if (dto.EmployeeCurrentDepartmentId.HasValue &&
                dto.EmployeeCurrentDepartmentId.Value == employee.DepartmentId)
            {
                // =====================================================
                // Confirmed: Transfer employee and assign as manager
                // =====================================================

                var oldDeptId = employee.DepartmentId;

                var oldValues = new
                {
                    EmployeeOldDepartmentId = employee.DepartmentId,
                    department.ManagerEmployeeId,
                    department.HasManager
                };

                employee.DepartmentId = id;
                department.ManagerEmployeeId = dto.ManagerEmployeeId.Value;
                department.HasManager = true;

                await _unitOfWork.ExecuteAsync(async () =>
                {
                    await _context.SaveChangesAsync(cancellationToken);

                    var newValues = new
                    {
                        EmployeeNewDepartmentId = employee.DepartmentId,
                        department.ManagerEmployeeId,
                        department.HasManager
                    };

                    await _auditService.LogAsync(
                        action: AuditActions.AssignManager,
                        entityName: nameof(Department),
                        entityId: department.Id.ToString(),
                        oldValues: oldValues,
                        newValues: newValues,
                        cancellationToken: cancellationToken);
                }, cancellationToken);

                // =========================================================
                // Notifications
                // =========================================================

                try
                {
                    var oldDept =
                        await _context.Departments
                            .AsNoTracking()
                            .FirstOrDefaultAsync(
                                x => x.Id == oldDeptId,
                                cancellationToken);

                    var oldDeptName =
                        oldDept?.NameEn
                            ?? "your previous department";

                    var notifiedRecipients =
                        new HashSet<string>(StringComparer.Ordinal);

                    if (!string.IsNullOrWhiteSpace(employee.UserId))
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    employee.UserId,
                                Title =
                                    "Manager Assigned",
                                Message =
                                    $"You have been transferred from {oldDeptName} to {department.NameEn} and assigned as manager.",
                                Type =
                                    NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module =
                                    "Department",
                                EntityType =
                                    "Department",
                                EntityId =
                                    department.Id
                            },
                            cancellationToken);

                        notifiedRecipients.Add(employee.UserId);
                    }

                    var adminUserId =
                        await _notificationRecipientResolver
                            .ResolveAdministrativeRecipientAsync(
                                employee.Id,
                                department.Id,
                                cancellationToken);

                    if (!string.IsNullOrWhiteSpace(adminUserId) &&
                        !notifiedRecipients.Contains(adminUserId))
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    adminUserId,
                                Title =
                                    "Manager Assigned",
                                Message =
                                    $"{employee.User.FullName} has been transferred from {oldDeptName} and assigned as manager of {department.NameEn}.",
                                Type =
                                    NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module =
                                    "Department",
                                EntityType =
                                    "Department",
                                EntityId =
                                    department.Id
                            },
                            cancellationToken);
                    }
                }
                catch
                {
                    // Notification failure must not affect
                    // the Department operation.
                }

                var confirmResult = new DepartmentDto
                {
                    Id = department.Id,
                    Code = department.Code,
                    NameAr = department.NameAr,
                    NameEn = department.NameEn,
                    ManagerEmployeeId = department.ManagerEmployeeId,
                    IsActive = department.IsActive,
                    HasManager = department.HasManager
                };

                return Result<DepartmentDto>.Succeeded(
                    confirmResult,
                    "Department manager assigned successfully.");
            }

            // =========================================================
            // First Call (No Confirmation Yet) → Return Warning
            // =========================================================

            var employeeDept =
                await _context.Departments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == employee.DepartmentId,
                        cancellationToken);

            var warningResult = new DepartmentDto
            {
                Id = department.Id,
                Code = department.Code,
                NameAr = department.NameAr,
                NameEn = department.NameEn,
                ManagerEmployeeId = department.ManagerEmployeeId,
                IsActive = department.IsActive,
                HasManager = department.HasManager
            };

            return Result<DepartmentDto>.ConfirmationRequired(
                warningResult,
                $"This employee belongs to department '{employeeDept?.NameEn ?? "Unknown"}'. Please confirm transfer before assigning as manager.");
        }
        public async Task<Result> TransferDepartmentManagerAsync(int managerEmployeeId,
        TransferDepartmentManagerDto dto,
        CancellationToken cancellationToken = default)
        {
            string? transferredManagerUserId = null;
            string? transferredManagerName = null;
            string? oldDeptName = null;
            string? newDeptName = null;
            int capturedOldDeptId = 0;
            int capturedNewDeptId = 0;
            string? replacedManagerUserId = null;

            var result = await _unitOfWork.ExecuteAsync(async () =>
            {
                // =====================================================
                // Get Employee
                // =====================================================

                var employee =
                    await _context.Employees
                        .Include(x => x.User)
                        .FirstOrDefaultAsync(
                            x => x.Id == managerEmployeeId,
                            cancellationToken);

                if (employee == null)
                {
                    return Result.Failure(
                        "Employee not found.");
                }

                // =====================================================
                // Validate Employee is Active
                // =====================================================

                if (employee.Status != EmployeeStatus.Active)
                {
                    return Result.Failure(
                        "Only an active employee can be transferred as department manager.");
                }

                // =====================================================
                // Get Current Department (where employee is manager)
                // =====================================================

                var currentDepartment =
                    await _context.Departments
                        .FirstOrDefaultAsync(
                            x => x.ManagerEmployeeId == managerEmployeeId,
                            cancellationToken);

                if (currentDepartment == null)
                {
                    return Result.Failure(
                        "Employee is not assigned as a department manager.");
                }

                // =====================================================
                // Get Target Department
                // =====================================================

                var newDepartment =
                    await _context.Departments
                        .FirstOrDefaultAsync(
                            x => x.Id == dto.DepartmentId,
                            cancellationToken);

                if (newDepartment == null)
                {
                    return Result.Failure(
                        "Target department not found.");
                }

                // =====================================================
                // Validate Target Department is Active
                // =====================================================

                if (!newDepartment.IsActive)
                {
                    return Result.Failure(
                        "Cannot transfer manager to an inactive department.");
                }

                // =====================================================
                // Same Department Check
                // =====================================================

                if (currentDepartment.Id == newDepartment.Id)
                {
                    return Result.Failure(
                        "Manager already belongs to this department.");
                }

                // =====================================================
                // Capture Previous Target Manager
                // =====================================================

                var previousTargetManagerId =
                    newDepartment.ManagerEmployeeId;

                string? previousTargetManagerName = null;
                if (previousTargetManagerId.HasValue)
                {
                    var prevManager =
                        await _context.Employees
                            .Include(x => x.User)
                            .FirstOrDefaultAsync(
                                x => x.Id == previousTargetManagerId.Value,
                                cancellationToken);

                    if (prevManager?.User != null)
                    {
                        previousTargetManagerName =
                            prevManager.User.FullName;
                        replacedManagerUserId = prevManager.UserId;
                    }
                }

                // =====================================================
                // Step 0: Remove Employee Position If Assigned
                // =====================================================

                string? removedPositionName = null;

                if (employee.PositionId.HasValue)
                {
                    var assignedPosition =
                        await _context.Positions
                            .FirstOrDefaultAsync(
                                x =>
                                    x.Id ==
                                        employee.PositionId.Value,
                                cancellationToken);

                    removedPositionName =
                        assignedPosition?.NameEn;

                    var removedPositionId =
                        employee.PositionId;

                    employee.PositionId = null;

                    await _auditService.LogAsync(
                        action: AuditActions.Update,
                        entityName: nameof(Employee),
                        entityId:
                            employee.Id.ToString(),
                        oldValues: new
                        {
                            PositionId =
                                removedPositionId
                        },
                        newValues: new
                        {
                            PositionId =
                                (int?)null
                        },
                        cancellationToken:
                            cancellationToken);

                    try
                    {
                        if (!string.IsNullOrWhiteSpace(
                            employee.UserId))
                        {
                            await _notificationService
                                .CreateAsync(
                                    new CreateNotificationDto
                                    {
                                        RecipientUserId =
                                            employee.UserId,
                                        Title =
                                            "Position Removed",
                                        Message =
                                            $"You have been removed " +
                                            $"from the position " +
                                            $"'{removedPositionName ?? "N/A"}' " +
                                            $"as part of your manager transfer.",
                                        Type =
                                            NotificationType
                                                .Info,
                                        Priority =
                                            NotificationPriority
                                                .Normal,
                                        Module =
                                            "Department",
                                        EntityType =
                                            "Position",
                                        EntityId =
                                            removedPositionId
                                    },
                                    cancellationToken);
                        }
                    }
                    catch
                    {
                        // Notification failure must not
                        // affect the business operation.
                    }
                }

                // =====================================================
                // Capture Old Values for Audit
                // =====================================================

                var oldValues = new
                {
                    OldDepartmentId = currentDepartment.Id,
                    OldDepartmentName = currentDepartment.NameEn,
                    OldManagerId = currentDepartment.ManagerEmployeeId,
                    NewDepartmentId = newDepartment.Id,
                    NewDepartmentName = newDepartment.NameEn,
                    PreviousTargetManagerId = previousTargetManagerId,
                    PreviousTargetManagerName = previousTargetManagerName,
                    EmployeeDepartmentId = employee.DepartmentId
                };

                // =====================================================
                // Step 1: Remove Manager From Current Department
                // =====================================================

                currentDepartment.ManagerEmployeeId = null;
                currentDepartment.HasManager = false;

                // =====================================================
                // Step 2: If Target Has Manager, Remove Their Manager
                //         Status (They Stay in Their Department)
                // =====================================================

                if (previousTargetManagerId.HasValue)
                {
                    newDepartment.ManagerEmployeeId = null;
                    newDepartment.HasManager = false;
                }

                // =====================================================
                // Step 3: Transfer Employee to Target Department
                // =====================================================

                employee.DepartmentId = newDepartment.Id;

                // =====================================================
                // Step 4: Assign Transferred Employee as Manager
                // =====================================================

                newDepartment.ManagerEmployeeId = employee.Id;
                newDepartment.HasManager = true;

                // =====================================================
                // Save
                // =====================================================

                await _context.SaveChangesAsync(
                    cancellationToken);

                // =====================================================
                // Audit
                // =====================================================

                var newValues = new
                {
                    OldDepartmentId = currentDepartment.Id,
                    OldDepartmentName = currentDepartment.NameEn,
                    NewDepartmentId = newDepartment.Id,
                    NewDepartmentName = newDepartment.NameEn,
                    NewManagerId = employee.Id,
                    PreviousTargetManagerId = previousTargetManagerId,
                    PreviousTargetManagerName = previousTargetManagerName,
                    EmployeeDepartmentId = employee.DepartmentId
                };

                await _auditService.LogAsync(
                    action: AuditActions.AssignManager,
                    entityName: nameof(Department),
                    entityId: newDepartment.Id.ToString(),
                    oldValues: oldValues,
                    newValues: newValues,
                    cancellationToken: cancellationToken);

                // =====================================================
                // Capture Notification Data
                // =====================================================

                transferredManagerUserId = employee.UserId;
                transferredManagerName = employee.User.FullName;
                oldDeptName = currentDepartment.NameEn;
                newDeptName = newDepartment.NameEn;
                capturedOldDeptId = currentDepartment.Id;
                capturedNewDeptId = newDepartment.Id;

                return Result.Succeeded(
                    "Department manager transferred successfully.");
            }, cancellationToken);

            if (!result.Success)
                return result;

            // =========================================================
            // Notifications
            // =========================================================

            try
            {
                var notifiedRecipients =
                    new HashSet<string>(StringComparer.Ordinal);

                // 1. To transferred manager — composite
                if (!string.IsNullOrWhiteSpace(transferredManagerUserId))
                {
                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId =
                                transferredManagerUserId,
                            Title =
                                "Manager Transferred",
                            Message =
                                $"You have been transferred from {oldDeptName} to {newDeptName} and assigned as manager.",
                            Type =
                                NotificationType.Info,
                            Priority =
                                NotificationPriority.Normal,
                            Module =
                                "Department",
                            EntityType =
                                "Department",
                            EntityId =
                                capturedNewDeptId
                        },
                        cancellationToken);

                    notifiedRecipients.Add(transferredManagerUserId);
                }

                // 2. To replaced manager — if exists
                if (!string.IsNullOrWhiteSpace(replacedManagerUserId) &&
                    !notifiedRecipients.Contains(replacedManagerUserId))
                {
                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId =
                                replacedManagerUserId,
                            Title =
                                "Manager Replaced",
                            Message =
                                $"You are no longer the manager of {newDeptName}. You remain in your department.",
                            Type =
                                NotificationType.Info,
                            Priority =
                                NotificationPriority.Normal,
                            Module =
                                "Department",
                            EntityType =
                                "Department",
                            EntityId =
                                capturedNewDeptId
                        },
                        cancellationToken);

                    notifiedRecipients.Add(replacedManagerUserId);
                }

                // 3. To admin of old department
                var oldDeptAdmin =
                    await _notificationRecipientResolver
                        .ResolveAdministrativeRecipientAsync(
                            managerEmployeeId,
                            capturedOldDeptId,
                            cancellationToken);

                if (!string.IsNullOrWhiteSpace(oldDeptAdmin) &&
                    !notifiedRecipients.Contains(oldDeptAdmin))
                {
                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId =
                                oldDeptAdmin,
                            Title =
                                "Manager Transferred",
                            Message =
                                $"Your department manager has been transferred. {oldDeptName} no longer has a manager.",
                            Type =
                                NotificationType.Info,
                            Priority =
                                NotificationPriority.Normal,
                            Module =
                                "Department",
                            EntityType =
                                "Department",
                            EntityId =
                                capturedOldDeptId
                        },
                        cancellationToken);

                    notifiedRecipients.Add(oldDeptAdmin);
                }

                // 4. To admin of new department
                var newDeptAdmin =
                    await _notificationRecipientResolver
                        .ResolveAdministrativeRecipientAsync(
                            managerEmployeeId,
                            capturedNewDeptId,
                            cancellationToken);

                if (!string.IsNullOrWhiteSpace(newDeptAdmin) &&
                    !notifiedRecipients.Contains(newDeptAdmin))
                {
                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId =
                                newDeptAdmin,
                            Title =
                                "Manager Assigned",
                            Message =
                                $"A new manager, {transferredManagerName}, has been assigned to {newDeptName}.",
                            Type =
                                NotificationType.Info,
                            Priority =
                                NotificationPriority.Normal,
                            Module =
                                "Department",
                            EntityType =
                                "Department",
                            EntityId =
                                capturedNewDeptId
                        },
                        cancellationToken);
                }
            }
            catch
            {
                // Notification failure must not affect
                // the Department operation.
            }

            return result;
        }
        public async Task<Result> DeleteAsync(int id,
        CancellationToken cancellationToken = default)
        {
            return await _unitOfWork.ExecuteAsync(async () =>
            {
                // =====================================================
                // Get Department
                // =====================================================

                var department =
                    await _context.Departments
                        .FirstOrDefaultAsync(
                            x => x.Id == id,
                            cancellationToken);

                if (department == null)
                {
                    return Result.Failure(
                        "Department not found.");
                }

                // =====================================================
                // Check Employees
                // =====================================================

                var hasEmployees =
                    await _context.Employees
                        .AnyAsync(
                            x => x.DepartmentId == id,
                            cancellationToken);

                if (hasEmployees)
                {
                    return Result.Failure(
                        "Cannot delete department because it contains employees.");
                }

                // =====================================================
                // Capture Old Values
                // =====================================================

                var oldValues = new
                {
                    department.IsDeleted,
                    department.IsActive
                };

                // =====================================================
                // Soft Delete
                // =====================================================

                department.IsDeleted = true;
                department.IsActive = false;

                // =====================================================
                // Save
                // =====================================================

                await _context.SaveChangesAsync(
                    cancellationToken);

                // =====================================================
                // Audit
                // =====================================================

                await _auditService.LogAsync(
                    action: AuditActions.Delete,
                    entityName: nameof(Department),
                    entityId: department.Id.ToString(),
                    oldValues: oldValues,
                    newValues: new
                    {
                        department.IsDeleted,
                        department.IsActive
                    },
                    cancellationToken: cancellationToken);

                return Result.Succeeded(
                    "Department deleted successfully.");
            }, cancellationToken);
        }
        public async Task<Result> RestoreAsync(int id,
        CancellationToken cancellationToken = default)
        {
            return await _unitOfWork.ExecuteAsync(async () =>
            {
                // =====================================================
                // Get Deleted Department
                // =====================================================

                var department =
                    await _context.Departments
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(
                            x => x.Id == id,
                            cancellationToken);

                if (department == null)
                {
                    return Result.Failure(
                        "Department not found.");
                }

                // =====================================================
                // Check Current State
                // =====================================================

                if (!department.IsDeleted)
                {
                    return Result.Failure(
                        "Department is already active.");
                }

                // =====================================================
                // Capture Old Values
                // =====================================================

                var oldValues = new
                {
                    department.IsDeleted,
                    department.IsActive
                };

                // =====================================================
                // Restore
                // =====================================================

                department.IsDeleted = false;
                department.IsActive = true;

                // =====================================================
                // Save
                // =====================================================

                await _context.SaveChangesAsync(
                    cancellationToken);

                // =====================================================
                // Audit
                // =====================================================

                await _auditService.LogAsync(
                    action: AuditActions.Restore,
                    entityName: nameof(Department),
                    entityId: department.Id.ToString(),
                    oldValues: oldValues,
                    newValues: new
                    {
                        department.IsDeleted,
                        department.IsActive
                    },
                    cancellationToken: cancellationToken);

                return Result.Succeeded(
                    "Department restored successfully.");
            }, cancellationToken);
        }
        public async Task<Result<List<LookupDto>>> GetLookupAsync(
        CancellationToken cancellationToken = default)
        {
            var departments =
                await _context.Departments
                    .AsNoTracking()
                    .Where(x => x.IsActive)
                    .Select(x => new LookupDto
                    {
                        Value = x.Id.ToString(),
                        Text = x.NameAr,
                        NameAr = x.NameAr,
                        NameEn = x.NameEn
                    })
                    .OrderBy(x => x.Text)
                    .ToListAsync(cancellationToken);

            return Result<List<LookupDto>>.Succeeded(
                departments);
        }
        public async Task<Result<List<LookupDto>>> GetDepartmentsWithoutManagerAsync(
        CancellationToken cancellationToken = default)
        {
            var departments =
                await _context.Departments
                    .AsNoTracking()
                    .Where(x =>
                        x.IsActive &&
                        !x.HasManager)
                    .Select(x => new LookupDto
                    {
                        Value = x.Id.ToString(),
                        Text = x.NameAr,
                        NameAr = x.NameAr,
                        NameEn = x.NameEn
                    })
                    .OrderBy(x => x.Text)
                    .ToListAsync(cancellationToken);

            return Result<List<LookupDto>>.Succeeded(
                departments);
        }

        public async Task<Result<List<DepartmentListDto>>> GetDeletedAsync(
            CancellationToken cancellationToken = default)
        {
            var departments =
                await _context.Departments
                    .AsNoTracking()
                    .IgnoreQueryFilters()
                    .Where(x => x.IsDeleted)
                    .Select(x => new DepartmentListDto
                    {
                        Id = x.Id,
                        Code = x.Code,
                        NameAr = x.NameAr,
                        NameEn = x.NameEn,
                        ManagerName = x.ManagerEmployee != null
                            ? x.ManagerEmployee.User.FullName
                            : null,
                        IsActive = x.IsActive,
                        EmployeeCount = x.Employees.Count(
                            e => !e.IsDeleted)
                    })
                    .OrderBy(x => x.Id)
                    .ToListAsync(cancellationToken);

            return Result<List<DepartmentListDto>>.Succeeded(
                departments);
        }

        //===================Helpers=================
        private async Task<string> GenerateDepartmentCodeAsync(
          CancellationToken cancellationToken = default)
        {
            var lastDepartment =
                await _context.Departments
                    .OrderByDescending(x => x.Id)
                    .FirstOrDefaultAsync(cancellationToken);

            if (lastDepartment == null)
                return "DEP0001";

            return $"DEP{lastDepartment.Id + 1:D4}";
        }
    }
}