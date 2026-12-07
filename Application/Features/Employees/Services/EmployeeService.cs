using MicroERP.Application.Common.DTOs;
using MicroERP.Application.Common.Exceptions;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Mappings;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.Auth.DTOs;
using MicroERP.Application.Features.Authorization.Auth.Interfaces;
using MicroERP.Application.Features.Departments.Interfaces;
using MicroERP.Application.Features.Documents.EmployeeDocuments.Interfaces;
using MicroERP.Application.Features.Employees.DTOs;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Leaves.EmployeeLeaveBalances.Interfaces;
using MicroERP.Application.Features.Notifications.DTOs;
using MicroERP.Application.Features.Notifications.Interfaces;
using MicroERP.Domin.Enums;
using MicroERP.Domain.Audit;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Identity;
using Microsoft.EntityFrameworkCore;


namespace MicroERP.Application.Features.Employees.Services
{
    public class EmployeeService : IEmployeeService
    {
        private readonly IApplicationDbContext _context;
        private readonly IdentityService _authService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IPositionAssignmentLock _positionLock;
        private readonly IAuditService _auditService;
        private readonly IEmployeeQueries _employeeQueries;
        private readonly IDepartmentQueries _departmentQueries;
        private readonly ILeaveBalanceGenerator _leaveBalanceGenerator;
        private readonly IEmployeeDocumentService _employeeDocumentService;
        private readonly INotificationService _notificationService;
        private readonly INotificationRecipientResolver _notificationRecipientResolver;

        public EmployeeService(
           IApplicationDbContext context,
           IdentityService authService,
           IUnitOfWork unitOfWork,
           IPositionAssignmentLock positionLock,
           IAuditService auditService,
           IEmployeeQueries employeeQueries,
           IDepartmentQueries departmentQueries,
           ILeaveBalanceGenerator leaveBalanceGenerator,
           IEmployeeDocumentService employeeDocumentService,
           INotificationService notificationService,
           INotificationRecipientResolver notificationRecipientResolver)
        {
            _context = context;
            _authService = authService;
            _unitOfWork = unitOfWork;
            _positionLock = positionLock;
            _auditService = auditService;
            _employeeQueries = employeeQueries;
            _departmentQueries = departmentQueries;
            _leaveBalanceGenerator = leaveBalanceGenerator;
            _employeeDocumentService = employeeDocumentService;
            _notificationService = notificationService;
            _notificationRecipientResolver = notificationRecipientResolver;
        }


        public async Task<Result<CreateEmployeeResultDto>> CreateAsync(CreateEmployeeDto dto,
        CancellationToken cancellationToken = default)
        {
            string? createdUserId = null;

            try
            {
                dto.FullName = dto.FullName.Trim();
                dto.Phone = dto.Phone.Trim();

                if (!string.IsNullOrWhiteSpace(dto.Email))
                    dto.Email = dto.Email.Trim().ToLower();

                if (dto.Salary <= 0)
                    return Result<CreateEmployeeResultDto>.Failure(
                        "Salary must be greater than zero.");

                var department =
                    await _departmentQueries
                        .GetByIdAsync(dto.DepartmentId);

                if (department is null)
                    return Result<CreateEmployeeResultDto>.Failure(
                        "Department not found.");

                var phoneExists =
                    await _employeeQueries
                        .PhoneExistsAsync(dto.Phone);

                if (phoneExists)
                    return Result<CreateEmployeeResultDto>.Failure(
                        "Phone already exists.");

                var userResult =
                    await _authService.CreateEmployeeUserAsync(
                        new CreateEmployeeUserDto
                        {
                            FullName = dto.FullName,
                            Email = dto.Email
                        });

                if (!userResult.Success ||
                    userResult.Data is null)
                {
                    return Result<CreateEmployeeResultDto>.Failure(
                        string.IsNullOrWhiteSpace(userResult.Message)
                            ? "Failed to create employee user."
                            : userResult.Message);
                }

                createdUserId = userResult.Data.UserId;

                var result =
                    await _unitOfWork.ExecuteAsync(async () =>
                    {
                        var employee = new Employee
                        {
                            Phone = dto.Phone,
                            Salary = dto.Salary,
                            DepartmentId = dto.DepartmentId,
                            UserId = userResult.Data.UserId
                        };

                        _context.Employees.Add(employee);

                        var employeeGroup =
                            await _context.PermissionGroups
                                .FirstOrDefaultAsync(
                                    x => x.Key == "Employee",
                                    cancellationToken);

                        if (employeeGroup is null)
                            return Result<CreateEmployeeResultDto>.Failure(
                                "Employee permission group not found.");

                        var assignmentExists =
                            await _context.UserPermissionAssignments
                                .AnyAsync(
                                    x =>
                                        x.UserId ==
                                            userResult.Data.UserId &&
                                        x.PermissionGroupId ==
                                            employeeGroup.Id,
                                    cancellationToken);

                        if (!assignmentExists)
                        {
                            _context.UserPermissionAssignments.Add(
                                new UserPermissionAssignment
                                {
                                    UserId = userResult.Data.UserId,
                                    PermissionGroupId =
                                        employeeGroup.Id
                                });
                        }

                        await _context.SaveChangesAsync(
                            cancellationToken);

                        await _leaveBalanceGenerator
                            .GenerateForEmployeeAsync(
                                employee.Id,
                                DateTime.UtcNow.Year,
                                cancellationToken);

                        await _auditService.LogAsync(
                            AuditActions.Create,
                            nameof(Employee),
                            employee.Id.ToString(),
                            null,
                            new
                            {
                                employee.Phone,
                                employee.Salary,
                                employee.DepartmentId,
                                employee.UserId
                            });

                        return Result<CreateEmployeeResultDto>.Succeeded(
                            new CreateEmployeeResultDto
                            {
                                EmployeeId = employee.Id,
                                UserName =
                                    userResult.Data.UserName,
                                GeneratedPassword =
                                    userResult.Data.Password
                            },
                            "Employee created successfully.");
                    });

                if (!result.Success)
                {
                    if (!string.IsNullOrWhiteSpace(createdUserId))
                        await _authService.DeleteUserAsync(
                            createdUserId);

                    return result;
                }

                // =========================================================
                // Notifications
                // =========================================================

                try
                {
                    var newEmployeeUserId =
                        userResult.Data.UserId;
                    var newEmployeeId =
                        result.Data.EmployeeId;
                    var userName =
                        result.Data.UserName;

                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId =
                                newEmployeeUserId,
                            Title =
                                "Welcome to MicroERP",
                            Message =
                                $"Welcome to MicroERP. We are happy to have you in the {department.NameEn} department.",
                            Type =
                                NotificationType.Info,
                            Priority =
                                NotificationPriority.Normal,
                            Module =
                                "Employee",
                            EntityType =
                                "Employee",
                            EntityId =
                                newEmployeeId
                        },
                        cancellationToken);

                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId =
                                newEmployeeUserId,
                            Title =
                                "Account Created",
                            Message =
                                $"Your MicroERP account has been created. Username: {userName}. Please change your initial password after your first login.",
                            Type =
                                NotificationType.Warning,
                            Priority =
                                NotificationPriority.High,
                            Module =
                                "Employee",
                            EntityType =
                                "Employee",
                            EntityId =
                                newEmployeeId
                        },
                        cancellationToken);

                    if (department.ManagerEmployeeId.HasValue &&
                        department.ManagerEmployeeId !=
                            newEmployeeId)
                    {
                        var managerEmployee =
                            await _employeeQueries.GetByIdAsync(
                                department.ManagerEmployeeId
                                    .Value);

                        if (managerEmployee is not null)
                        {
                            await _notificationService.CreateAsync(
                                new CreateNotificationDto
                                {
                                    RecipientUserId =
                                        managerEmployee
                                            .UserId,
                                    Title =
                                        "New Employee Added",
                                    Message =
                                        $"A new employee, {dto.FullName}, has been added to your department ({department.NameEn}).",
                                    Type =
                                        NotificationType
                                            .Info,
                                    Priority =
                                        NotificationPriority
                                            .Normal,
                                    Module =
                                        "Employee",
                                    EntityType =
                                        "Employee",
                                    EntityId =
                                        newEmployeeId
                                },
                                cancellationToken);
                        }
                    }
                }
                catch
                {
                    // Notification failure must not
                    // affect the Employee operation.
                }

                return result;
            }
            catch (Exception)
            {
                if (!string.IsNullOrWhiteSpace(createdUserId))
                {
                    try
                    {
                        await _authService.DeleteUserAsync(
                            createdUserId);
                    }
                    catch
                    {
                        // Do not replace the original failure.
                    }
                }

                return Result<CreateEmployeeResultDto>.Failure(
                    "An unexpected error occurred.");
            }
        }

        public async Task<Result<List<EmployeeListDto>>> GetAllAsync(
            EmployeeFilterDto? filter = null)
        {
            var data = await _employeeQueries.GetAllAsync(filter);

            return Result<List<EmployeeListDto>>.Succeeded(data);
        }

        public async Task<Result<EmployeeDto>> GetByIdAsync(int id,
        CancellationToken cancellationToken = default)
        {
            try
            {
                var employee =
                    await _employeeQueries
                        .GetByIdWithUserAndDepartmentAsync(id);

                if (employee is null)
                {
                    return Result<EmployeeDto>.Failure(
                        "Employee not found.");
                }

                return Result<EmployeeDto>.Succeeded(
                    employee.ToDto());
            }
            catch (Exception)
            {
                return Result<EmployeeDto>.Failure(
                    "An unexpected error occurred.");
            }
        }

        public async Task<Result<List<EmployeeListDto>>> GetDeletedAsync()
        {
            var data = await _employeeQueries.GetDeletedAsync();

            return Result<List<EmployeeListDto>>.Succeeded(data);
        }

        public async Task<Result> TransferEmployeeAsync(int employeeId,
        TransferEmployeeDto dto,
        CancellationToken cancellationToken = default)
        {
            try
            {
                string? transferEmployeeUserId = null;
                string? transferEmployeeName = null;
                string? oldDeptName = null;
                string? newDeptName = null;
                int capturedOldDeptId = 0;
                int capturedNewDeptId = 0;

                const int maxTransferAttempts = 3;

                Result? result = null;

                async Task<Result> RunTransferAsync(
                    int? currentPositionId)
                {
                    return await _positionLock.ExecuteAsync(
                        currentPositionId,
                        employeeId,
                        async scope =>
                        {
                            if (scope.Employee is null)
                            {
                                return Result.Failure(
                                    "Employee not found.");
                            }

                            if (scope.Employee.PositionId !=
                                currentPositionId)
                            {
                                throw new StalePositionAssignmentException();
                            }

                            var employee =
                                await _employeeQueries.GetByIdAsync(employeeId);

                            if (employee is null)
                                return Result.Failure(
                                    "Employee not found.");

                            var managedDept =
                                await _departmentQueries
                                    .GetByManagerIdAsync(
                                        employee.Id);

                            if (managedDept is not null)
                            {
                                return Result.Failure(
                                    "Cannot transfer a department " +
                                    "manager through ordinary " +
                                    "transfer. Use the dedicated " +
                                    "Manager Transfer flow.");
                            }

                            var newDepartment =
                                await _departmentQueries.GetByIdAsync(
                                    dto.DepartmentId);

                            if (newDepartment is null)
                                return Result.Failure(
                                    "Department not found.");

                            if (!newDepartment.IsActive)
                                return Result.Failure(
                                    "Cannot transfer employee to an inactive department.");

                            if (employee.DepartmentId == dto.DepartmentId)
                                return Result.Failure(
                                    "Employee already belongs to this department.");

                            if (employee.PositionId.HasValue)
                            {
                                var currentPosition =
                                    await _context.Positions
                                        .FirstOrDefaultAsync(
                                            x => x.Id ==
                                                employee.PositionId.Value,
                                            cancellationToken);

                                if (currentPosition is not null &&
                                    currentPosition.AssignmentType
                                        == PositionAssignmentType
                                            .SinglePerDepartment)
                                {
                                    var conflictExists =
                                        await _context.Employees
                                            .AnyAsync(
                                                x =>
                                                    x.PositionId ==
                                                        employee.PositionId &&
                                                    x.DepartmentId ==
                                                        dto.DepartmentId &&
                                                    x.Id != employee.Id,
                                                cancellationToken);

                                    if (conflictExists)
                                    {
                                        return Result.Failure(
                                            "Cannot transfer employee. " +
                                            "The current position is already " +
                                            "assigned to another employee in " +
                                            "the target department.");
                                    }
                                }
                            }

                            var oldDepartmentId =
                                employee.DepartmentId;

                            employee.DepartmentId =
                                dto.DepartmentId;

                            await _auditService.LogAsync(
                                AuditActions.Update,
                                nameof(Employee),
                                employee.Id.ToString(),
                                new
                                {
                                    DepartmentId = oldDepartmentId
                                },
                                new
                                {
                                    employee.DepartmentId
                                });

                            await _context.SaveChangesAsync(
                                cancellationToken);

                            transferEmployeeUserId =
                                employee.UserId;
                            transferEmployeeName =
                                employee.User.FullName;
                            var oldDepartment =
                                await _departmentQueries.GetByIdAsync(
                                    oldDepartmentId);
                            oldDeptName =
                                oldDepartment?.NameEn;
                            newDeptName =
                                newDepartment.NameEn;
                            capturedOldDeptId =
                                oldDepartmentId;
                            capturedNewDeptId =
                                dto.DepartmentId;

                            return Result.Succeeded(
                                "Employee transferred successfully.");
                        },
                        cancellationToken);
                }

                for (var attempt = 1;
                    attempt <= maxTransferAttempts;
                    attempt++)
                {
                    var currentPositionId =
                        await _context.Employees
                            .AsNoTracking()
                            .Where(x => x.Id == employeeId)
                            .Select(x => (int?)x.PositionId)
                            .FirstOrDefaultAsync(
                                cancellationToken);

                    try
                    {
                        result = await RunTransferAsync(
                            currentPositionId);

                        break;
                    }
                    catch (StalePositionAssignmentException)
                        when (attempt < maxTransferAttempts)
                    {
                        // The employee's position changed
                        // concurrently between the unlocked
                        // pre-read and the position lock.
                        // Retry using the state observed
                        // under the lock.
                    }
                }

                if (result is null)
                {
                    return Result.Failure(
                        "An unexpected error occurred.");
                }

                if (!result.Success)
                    return result;

                // =========================================================
                // Notifications
                // =========================================================

                try
                {
                    var notifiedRecipients =
                        new HashSet<string>();

                    if (!string.IsNullOrWhiteSpace(
                        transferEmployeeUserId))
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    transferEmployeeUserId,
                                Title =
                                    "Department Transfer",
                                Message =
                                    $"You have been transferred from {oldDeptName ?? "your previous department"} to {newDeptName ?? "a new department"}.",
                                Type =
                                    NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module =
                                    "Employee",
                                EntityType =
                                    "Employee",
                                EntityId =
                                    employeeId
                            },
                            cancellationToken);

                        notifiedRecipients.Add(
                            transferEmployeeUserId);
                    }

                    var previousManagerUserId =
                        await _notificationRecipientResolver
                            .ResolveAdministrativeRecipientAsync(
                                employeeId,
                                capturedOldDeptId,
                                cancellationToken);

                    if (!string.IsNullOrWhiteSpace(
                        previousManagerUserId) &&
                        !notifiedRecipients.Contains(
                            previousManagerUserId))
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    previousManagerUserId,
                                Title =
                                    "Employee Transferred",
                                Message =
                                    $"{transferEmployeeName ?? "An employee"} has been transferred from your department to {newDeptName ?? "a new department"}.",
                                Type =
                                    NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module =
                                    "Employee",
                                EntityType =
                                    "Employee",
                                EntityId =
                                    employeeId
                            },
                            cancellationToken);

                        notifiedRecipients.Add(
                            previousManagerUserId);
                    }

                    var newManagerUserId =
                        await _notificationRecipientResolver
                            .ResolveAdministrativeRecipientAsync(
                                employeeId,
                                capturedNewDeptId,
                                cancellationToken);

                    if (!string.IsNullOrWhiteSpace(
                        newManagerUserId) &&
                        !notifiedRecipients.Contains(
                            newManagerUserId))
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    newManagerUserId,
                                Title =
                                    "Employee Transferred",
                                Message =
                                    $"{transferEmployeeName ?? "An employee"} has been transferred to your department from {oldDeptName ?? "a previous department"}.",
                                Type =
                                    NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module =
                                    "Employee",
                                EntityType =
                                    "Employee",
                                EntityId =
                                    employeeId
                            },
                            cancellationToken);
                    }
                }
                catch
                {
                    // Notification failure must not
                    // affect the Employee operation.
                }

                return result;
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }


        public async Task<Result> UpdateSalaryAsync(int employeeId,
        UpdateEmployeeSalaryDto dto,
        CancellationToken cancellationToken = default)
        {
            try
            {
                string? salaryEmployeeUserId = null;
                decimal newSalary = 0;

                var result =
                    await _unitOfWork.ExecuteAsync(async () =>
                    {
                        if (dto.Salary <= 0)
                            return Result.Failure(
                                "Salary must be greater than zero.");

                        var employee =
                            await _employeeQueries
                                .GetByIdAsync(employeeId);

                        if (employee is null)
                            return Result.Failure(
                                "Employee not found.");

                        if (employee.Salary == dto.Salary)
                            return Result.Failure(
                                "The new salary is the same as the current salary.");

                        var oldValues = new
                        {
                            employee.Salary
                        };

                        employee.Salary =
                            dto.Salary;

                        await _context.SaveChangesAsync(
                            cancellationToken);

                        await _auditService.LogAsync(
                            AuditActions.Update,
                            nameof(Employee),
                            employee.Id.ToString(),
                            oldValues,
                            new
                            {
                                employee.Salary
                            });

                        salaryEmployeeUserId =
                            employee.UserId;
                        newSalary =
                            dto.Salary;

                        return Result.Succeeded(
                            "Employee salary updated successfully.");
                    });

                if (!result.Success)
                    return result;

                // =========================================================
                // Notification
                // =========================================================

                try
                {
                    if (!string.IsNullOrWhiteSpace(
                        salaryEmployeeUserId))
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    salaryEmployeeUserId,
                                Title =
                                    "Salary Updated",
                                Message =
                                    $"Your salary has been updated to {newSalary:N2}.",
                                Type =
                                    NotificationType.Info,
                                Priority =
                                    NotificationPriority.Normal,
                                Module =
                                    "Employee",
                                EntityType =
                                    "Employee",
                                EntityId =
                                    employeeId
                            },
                            cancellationToken);
                    }
                }
                catch
                {
                    // Notification failure must not
                    // affect the Employee operation.
                }

                return result;
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }


        public async Task<Result> UpdateAsync(int id,
        UpdateEmployeeDto dto,
        CancellationToken cancellationToken = default)
        {
            try
            {
                var employee =
                    await _employeeQueries
                        .GetByIdWithUserAsync(id);

                if (employee is null)
                    return Result.Failure(
                        "Employee not found.");

                var oldValues = new
                {
                    FullName = employee.User.FullName,
                    Email = employee.User.Email,
                    employee.Phone
                };

              var fullName =
    string.IsNullOrWhiteSpace(dto.FullName)
        ? employee.User.FullName
        : dto.FullName.Trim();

     var email =
    string.IsNullOrWhiteSpace(dto.Email)
        ? employee.User.Email
        : dto.Email.Trim().ToLower();

    var phone =
    string.IsNullOrWhiteSpace(dto.Phone)
        ? employee.Phone
        : dto.Phone.Trim();

                if (!string.Equals(
                        phone,
                        employee.Phone,
                        StringComparison.Ordinal))
                {
                    var phoneExists =
                        await _employeeQueries
                            .PhoneExistsAsync(
                                phone,
                                id);

                    if (phoneExists)
                        return Result.Failure(
                            "Phone already exists.");
                }

                if (!string.Equals(
              email,
              employee.User.Email,
              StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(email))
                    {
                        return Result.Failure(
                            "Employee email cannot be empty.");
                    }

                    var result =
                        await _authService.ChangeEmailAsync(
                            new ChangeEmailDto
                            {
                                UserId = employee.UserId,
                                Email = email
                            });

                    if (!result.Success)
                        return Result.Failure(
                            string.IsNullOrWhiteSpace(result.Message)
                                ? "Failed to update employee email."
                                : result.Message);
                }

                if (!string.Equals(
                        fullName,
                        employee.User.FullName,
                        StringComparison.Ordinal))
                {
                    var authResult =
                        await _authService
                            .UpdateEmployeeUserAsync(
                                employee.UserId,
                                fullName);

                    if (!authResult.Success)
                        return Result.Failure(
                            string.IsNullOrWhiteSpace(
                                authResult.Message)
                                    ? "Failed to update employee name."
                                    : authResult.Message);
                }

                employee.Phone = phone;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await _auditService.LogAsync(
                    AuditActions.Update,
                    nameof(Employee),
                    employee.Id.ToString(),
                    oldValues,
                    new
                    {
                        FullName = fullName,
                        Email = email,
                        Phone = phone
                    });

                // =========================================================
                // Email change notification
                // =========================================================

                if (!string.Equals(
                    email,
                    oldValues.Email,
                    StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        await _notificationService.CreateAsync(
                            new CreateNotificationDto
                            {
                                RecipientUserId =
                                    employee.UserId,
                                Title =
                                    "Email Changed",
                                Message =
                                    $"Your MicroERP account email has been changed to {email}.",
                                Type =
                                    NotificationType
                                        .Warning,
                                Priority =
                                    NotificationPriority
                                        .High,
                                Module =
                                    "Employee",
                                EntityType =
                                    "Employee",
                                EntityId =
                                    employee.Id
                            },
                            cancellationToken);
                    }
                    catch
                    {
                        // Notification failure must not
                        // affect the Employee operation.
                    }
                }

                return Result.Succeeded(
                    "Employee updated successfully.");
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }

        public async Task<Result> AssignWorkScheduleToEmployeeAsync(int employeeId,int workScheduleId,
        CancellationToken cancellationToken = default)
        {
            try
            {
                var employee =
                    await _context.Employees
                        .FirstOrDefaultAsync(
                            x => x.Id == employeeId,
                            cancellationToken);

                if (employee is null)
                    return Result.Failure(
                        "Employee not found.");

                var workScheduleExists =
                    await _context.WorkSchedules
                        .AnyAsync(
                            x => x.Id == workScheduleId,
                            cancellationToken);

                if (!workScheduleExists)
                    return Result.Failure(
                        "Work schedule not found.");

                if (employee.WorkScheduleId == workScheduleId)
                    return Result.Failure(
                        "Employee is already assigned to this work schedule.");

                var oldWorkScheduleId =
                    employee.WorkScheduleId;

                employee.WorkScheduleId = workScheduleId;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await _auditService.LogAsync(
                    AuditActions.Update,
                    nameof(Employee),
                    employee.Id.ToString(),
                    new
                    {
                        WorkScheduleId = oldWorkScheduleId
                    },
                    new
                    {
                        employee.WorkScheduleId
                    });

                // =========================================================
                // Notification
                // =========================================================

                try
                {
                    var workSchedule =
                        await _context.WorkSchedules
                            .FirstOrDefaultAsync(
                                x => x.Id == workScheduleId,
                                cancellationToken);

                    var scheduleName =
                        workSchedule?.Name
                            ?? "your assigned schedule";

                    await _notificationService.CreateAsync(
                        new CreateNotificationDto
                        {
                            RecipientUserId =
                                employee.UserId,
                            Title =
                                "Work Schedule Updated",
                            Message =
                                $"Your work schedule has been updated to: {scheduleName}.",
                            Type =
                                NotificationType.Info,
                            Priority =
                                NotificationPriority.Normal,
                            Module =
                                "Employee",
                            EntityType =
                                "Employee",
                            EntityId =
                                employeeId
                        },
                        cancellationToken);
                }
                catch
                {
                    // Notification failure must not
                    // affect the Employee operation.
                }

                return Result.Succeeded(
                    "Work schedule assigned to employee successfully.");
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }

        public async Task<Result> AssignWorkScheduleToDepartmentAsync(int departmentId,int workScheduleId,
        CancellationToken cancellationToken = default)
        {
            try
            {
                var departmentExists =
                    await _context.Departments
                        .AnyAsync(
                            x => x.Id == departmentId,
                            cancellationToken);

                if (!departmentExists)
                    return Result.Failure(
                        "Department not found.");

                var workScheduleExists =
                    await _context.WorkSchedules
                        .AnyAsync(
                            x => x.Id == workScheduleId,
                            cancellationToken);

                if (!workScheduleExists)
                    return Result.Failure(
                        "Work schedule not found.");

                var employees =
                    await _context.Employees
                        .Where(x =>
                            x.DepartmentId == departmentId)
                        .ToListAsync(cancellationToken);

                if (employees.Count == 0)
                    return Result.Failure(
                        "No employees found in this department.");

                var workSchedule =
                    await _context.WorkSchedules
                        .FirstOrDefaultAsync(
                            x => x.Id == workScheduleId,
                            cancellationToken);

                string scheduleName =
                    workSchedule?.Name
                        ?? "the assigned schedule";

                foreach (var employee in employees)
                {
                    employee.WorkScheduleId = workScheduleId;
                }

                await _context.SaveChangesAsync(
                    cancellationToken);

                // =========================================================
                // Notifications
                // =========================================================

                try
                {
                    int affectedCount =
                        employees.Count;

                    if (affectedCount <= 30)
                    {
                        var notified =
                            new HashSet<string>(
                                StringComparer.Ordinal);

                        foreach (var emp in employees)
                        {
                            if (string.IsNullOrWhiteSpace(
                                emp.UserId))
                                continue;

                            if (!notified.Add(
                                emp.UserId))
                                continue;

                            await _notificationService
                                .CreateAsync(
                                    new CreateNotificationDto
                                    {
                                        RecipientUserId =
                                            emp.UserId,
                                        Title =
                                            "Work Schedule Updated",
                                        Message =
                                            $"Your work schedule has been updated to: {scheduleName}.",
                                        Type =
                                            NotificationType.Info,
                                        Priority =
                                            NotificationPriority.Normal,
                                        Module =
                                            "Employee",
                                        EntityType =
                                            "Employee",
                                        EntityId =
                                            emp.Id
                                    },
                                    cancellationToken);
                        }
                    }
                    else
                    {
                        string? adminRecipient =
                            await _notificationRecipientResolver
                                .ResolveAdministrativeRecipientAsync(
                                    employees[0].Id,
                                    departmentId,
                                    cancellationToken);

                        if (!string.IsNullOrWhiteSpace(
                            adminRecipient))
                        {
                            await _notificationService
                                .CreateAsync(
                                    new CreateNotificationDto
                                    {
                                        RecipientUserId =
                                            adminRecipient,
                                        Title =
                                            "Bulk Work Schedule Update",
                                        Message =
                                            $"Work schedule '{scheduleName}' has been assigned to {affectedCount} employees in your department.",
                                        Type =
                                            NotificationType.Info,
                                        Priority =
                                            NotificationPriority.Normal,
                                        Module =
                                            "Employee",
                                        EntityType =
                                            "Department",
                                        EntityId =
                                            departmentId
                                    },
                                    cancellationToken);
                        }
                    }
                }
                catch
                {
                    // Notification failure must not
                    // affect the Employee operation.
                }

                return Result.Succeeded(
                    "Work schedule assigned to department employees successfully.");
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }



        public async Task<Result> UnassignWorkScheduleAsync(int employeeId,
        CancellationToken cancellationToken = default)
        {
            try
            {
                var employee =
                    await _context.Employees
                        .FirstOrDefaultAsync(
                            x => x.Id == employeeId,
                            cancellationToken);

                if (employee is null)
                    return Result.Failure(
                        "Employee not found.");

                if (employee.WorkScheduleId == null)
                    return Result.Failure(
                        "Employee is not assigned to any work schedule.");

                var oldWorkScheduleId =
                    employee.WorkScheduleId;

                employee.WorkScheduleId = null;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await _auditService.LogAsync(
                    AuditActions.Update,
                    nameof(Employee),
                    employee.Id.ToString(),
                    new
                    {
                        WorkScheduleId = oldWorkScheduleId
                    },
                    new
                    {
                        employee.WorkScheduleId
                    });

                return Result.Succeeded();
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }



        public async Task<Result> DeleteAsync(int id,
        CancellationToken cancellationToken = default)
        {
            try
            {
                var employee =
                    await _employeeQueries.GetByIdAsync(id);

                if (employee is null)
                    return Result.Failure(
                        "Employee not found.");

                if (employee.IsDeleted)
                    return Result.Failure(
                        "Employee is already deleted.");

                var documentsResult =
                   await _employeeDocumentService.
                  DeleteByEmployeeAsync(
                   employee.Id,
                   cancellationToken);

                if (!documentsResult.Success)
                {
                    return Result.Failure(
                        documentsResult.Message);
                }
                var result =
                    await _authService.DeactivateUserAsync(
                        employee.UserId);

                if (!result.Success)
                    return Result.Failure(
                        result.Message);

                if (employee.PositionId.HasValue)
                {
                    var removedPositionId =
                        employee.PositionId;

                    var removedPosition =
                        await _context.Positions
                            .FirstOrDefaultAsync(
                                x =>
                                    x.Id ==
                                        removedPositionId.Value,
                                cancellationToken);

                    employee.PositionId = null;

                    await _auditService.LogAsync(
                        AuditActions.Update,
                        nameof(Employee),
                        employee.Id.ToString(),
                        new
                        {
                            PositionId =
                                removedPositionId
                        },
                        new
                        {
                            PositionId =
                                (int?)null
                        },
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
                                            $"'{removedPosition?.NameEn ?? "N/A"}' " +
                                            $"due to account deletion.",
                                        Type =
                                            NotificationType
                                                .Info,
                                        Priority =
                                            NotificationPriority
                                                .Normal,
                                        Module =
                                            "Employee",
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

                var oldValues = new
                {
                    employee.IsDeleted,
                    employee.IsActive
                };

                var managedDepartment =
                    await _departmentQueries
                        .GetByManagerIdAsync(employee.Id);

                if (managedDepartment is not null)
                {
                    managedDepartment.ManagerEmployeeId = null;
                    managedDepartment.HasManager = false;
                }

                employee.IsDeleted = true;
                employee.IsActive = false;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await _auditService.LogAsync(
                    AuditActions.Delete,
                    nameof(Employee),
                    employee.Id.ToString(),
                    oldValues,
                    new
                    {
                        employee.IsDeleted,
                        employee.IsActive
                    },
                    cancellationToken);

                return Result.Succeeded(
                    "Employee deleted successfully.");
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }


        public async Task<Result> RestoreAsync(int id,
       CancellationToken cancellationToken = default)
        {
            try
            {
                var employee =
                    await _employeeQueries.GetDeletedByIdAsync(id);

                if (employee is null)
                    return Result.Failure(
                        "Employee not found.");

                if (!employee.IsDeleted)
                    return Result.Failure(
                        "Employee is already active.");

                var oldValues = new
                {
                    employee.IsDeleted,
                    employee.IsActive
                };

                var result =
                    await _authService.ActivateUserAsync(
                        employee.UserId);

                if (!result.Success)
                    return Result.Failure(
                        string.IsNullOrWhiteSpace(result.Message)
                            ? "Failed to activate the employee user."
                            : result.Message);

                employee.IsDeleted = false;
                employee.IsActive = true;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await _auditService.LogAsync(
                    AuditActions.Restore,
                    nameof(Employee),
                    employee.Id.ToString(),
                    oldValues,
                    new
                    {
                        employee.IsDeleted,
                        employee.IsActive
                    });

                // =========================================================
                // Notification
                // =========================================================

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
                                        "Account Restored",
                                    Message =
                                        "Your account has been restored and reactivated. You can now access MicroERP again.",
                                    Type =
                                        NotificationType.Info,
                                    Priority =
                                        NotificationPriority.Normal,
                                    Module =
                                        "Employee",
                                    EntityType =
                                        "Employee",
                                    EntityId =
                                        employee.Id
                                },
                                cancellationToken);
                    }
                }
                catch
                {
                    // Notification failure must not
                    // affect the Employee operation.
                }

                return Result.Succeeded(
                    "Employee restored successfully.");
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }
      

        public async Task<Result> ChangeStatusAsync(
        int id,
        ChangeEmployeeStatusDto dto,
        CancellationToken cancellationToken = default)
        {
            try
            {
                var employee =
                    await _employeeQueries.GetByIdAsync(id);

                if (employee is null)
                {
                    return Result.Failure(
                        "Employee not found.");
                }

                if (employee.Status == dto.Status)
                {
                    return Result.Failure(
                        "Employee already has this status.");
                }

                var oldValues = new
                {
                    employee.Status,
                    employee.IsActive
                };

                // =========================================================
                // Active
                // =========================================================

                if (dto.Status == EmployeeStatus.Active)
                {
                    var activateResult =
                        await _authService.ActivateUserAsync(
                            employee.UserId);

                    if (!activateResult.Success)
                    {
                        return Result.Failure(
                            string.IsNullOrWhiteSpace(activateResult.Message)
                                ? "Failed to activate the employee user."
                                : activateResult.Message);
                    }

                    employee.Status = EmployeeStatus.Active;
                    employee.IsActive = true;
                }

                // =========================================================
                // On Leave
                // =========================================================

                else if (dto.Status == EmployeeStatus.OnLeave)
                {
                    employee.Status = EmployeeStatus.OnLeave;
                    employee.IsActive = true;
                }

                // =========================================================
                // Deactivated
                // =========================================================

                else if (dto.Status == EmployeeStatus.Deactivated)
                {
                    var deactivateResult =
                        await _authService.DeactivateUserAsync(
                            employee.UserId);

                    if (!deactivateResult.Success)
                    {
                        return Result.Failure(
                            string.IsNullOrWhiteSpace(deactivateResult.Message)
                                ? "Failed to deactivate the employee user."
                                : deactivateResult.Message);
                    }

                    employee.Status = EmployeeStatus.Deactivated;
                    employee.IsActive = false;
                }

                // =========================================================
                // Suspended
                // =========================================================

                else if (dto.Status == EmployeeStatus.Suspended)
                {
                    var deactivateResult =
                        await _authService.DeactivateUserAsync(
                            employee.UserId);

                    if (!deactivateResult.Success)
                    {
                        return Result.Failure(
                            string.IsNullOrWhiteSpace(deactivateResult.Message)
                                ? "Failed to deactivate the employee user."
                                : deactivateResult.Message);
                    }

                    employee.Status = EmployeeStatus.Suspended;
                    employee.IsActive = false;
                }

                // =========================================================
                // Resigned
                // =========================================================

                else if (dto.Status == EmployeeStatus.Resigned)
                {
                    var deactivateResult =
                        await _authService.DeactivateUserAsync(
                            employee.UserId);

                    if (!deactivateResult.Success)
                    {
                        return Result.Failure(
                            string.IsNullOrWhiteSpace(deactivateResult.Message)
                                ? "Failed to deactivate the employee user."
                                : deactivateResult.Message);
                    }

                    employee.Status = EmployeeStatus.Resigned;
                    employee.IsActive = false;
                }

                if ((dto.Status == EmployeeStatus.Resigned ||
                     dto.Status == EmployeeStatus.Deactivated) &&
                    employee.PositionId.HasValue)
                {
                    var removedPositionId =
                        employee.PositionId;

                    var removedPosition =
                        await _context.Positions
                            .FirstOrDefaultAsync(
                                x =>
                                    x.Id ==
                                        removedPositionId.Value,
                                cancellationToken);

                    employee.PositionId = null;

                    await _auditService.LogAsync(
                        AuditActions.Update,
                        nameof(Employee),
                        employee.Id.ToString(),
                        new
                        {
                            PositionId =
                                removedPositionId
                        },
                        new
                        {
                            PositionId =
                                (int?)null
                        },
                        cancellationToken);

                    try
                    {
                        if (!string.IsNullOrWhiteSpace(
                            employee.UserId))
                        {
                            var reason =
                                dto.Status ==
                                    EmployeeStatus.Resigned
                                        ? "resignation"
                                        : "deactivation";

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
                                            $"'{removedPosition?.NameEn ?? "N/A"}' " +
                                            $"due to {reason}.",
                                        Type =
                                            NotificationType
                                                .Info,
                                        Priority =
                                            NotificationPriority
                                                .Normal,
                                        Module =
                                            "Employee",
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

                await _context.SaveChangesAsync(
                    cancellationToken);

                await _auditService.LogAsync(
                    AuditActions.Update,
                    nameof(Employee),
                    employee.Id.ToString(),
                    oldValues,
                    new
                    {
                        employee.Status,
                        employee.IsActive
                    });

                // =========================================================
                // Notifications
                // =========================================================

                try
                {
                    EmployeeStatus newStatus =
                        employee.Status;

                    if (newStatus
                            == EmployeeStatus.Active)
                    {
                        string activeRecipient =
                            employee.UserId;

                        if (!string.IsNullOrWhiteSpace(
                            activeRecipient))
                        {
                            await _notificationService
                                .CreateAsync(
                                    new CreateNotificationDto
                                    {
                                        RecipientUserId =
                                            activeRecipient,
                                        Title =
                                            "Account Reactivated",
                                        Message =
                                            "Your account has been reactivated and is now active in MicroERP.",
                                        Type =
                                            NotificationType.Info,
                                        Priority =
                                            NotificationPriority.Normal,
                                        Module =
                                            "Employee",
                                        EntityType =
                                            "Employee",
                                        EntityId =
                                            employee.Id
                                    },
                                    cancellationToken);
                        }
                    }
                    else if (
                        newStatus
                            == EmployeeStatus.Suspended
                        || newStatus
                            == EmployeeStatus.Resigned)
                    {
                        string? adminRecipient =
                            await _notificationRecipientResolver
                                .ResolveAdministrativeRecipientAsync(
                                    employee.Id,
                                    employee.DepartmentId,
                                    cancellationToken);

                        if (!string.IsNullOrWhiteSpace(
                            adminRecipient)
                            && !string.Equals(
                                adminRecipient,
                                employee.UserId,
                                StringComparison.Ordinal))
                        {
                            string statusLabel =
                                newStatus
                                    == EmployeeStatus.Suspended
                                        ? "suspended"
                                        : "has resigned";

                            string departmentName =
                                employee.Department?.NameEn
                                    ?? "the department";

                            await _notificationService
                                .CreateAsync(
                                    new CreateNotificationDto
                                    {
                                        RecipientUserId =
                                            adminRecipient,
                                        Title =
                                            newStatus
                                                == EmployeeStatus.Suspended
                                                    ? "Employee Suspended"
                                                    : "Employee Resigned",
                                        Message =
                                            $"Employee {employee.User.FullName} ({departmentName}) {statusLabel}.",
                                        Type =
                                            newStatus
                                                == EmployeeStatus.Suspended
                                                    ? NotificationType.Warning
                                                    : NotificationType.Info,
                                        Priority =
                                            newStatus
                                                == EmployeeStatus.Suspended
                                                    ? NotificationPriority.High
                                                    : NotificationPriority.Normal,
                                        Module =
                                            "Employee",
                                        EntityType =
                                            "Employee",
                                        EntityId =
                                            employee.Id
                                    },
                                    cancellationToken);
                        }
                    }
                }
                catch
                {
                    // Notification failure must not
                    // affect the Employee operation.
                }

                return Result.Succeeded(
                    "Employee status changed successfully.");
            }
            catch (Exception)
            {
                return Result.Failure(
                    "An unexpected error occurred.");
            }
        }



        public async Task<Result<List<LookupDto>>> GetLookupAsync(
    CancellationToken cancellationToken = default)
        {
            try
            {
                var employees =
                 await _context.Employees
                     .AsNoTracking()
                     .Where(x => x.IsActive)
                     .OrderBy(x => x.User.FullName)
                     .Select(x => new LookupDto
                     {
                         Value = x.Id.ToString(),
                         Text = x.User.FullName
                     })
                     .ToListAsync(cancellationToken);

                return Result<List<LookupDto>>.Succeeded(
                    employees);
            }
            catch (Exception)
            {
                return Result<List<LookupDto>>.Failure(
                    "An unexpected error occurred.");
            }
        }


    }
}
