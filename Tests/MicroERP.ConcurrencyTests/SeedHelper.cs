using Microsoft.EntityFrameworkCore;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Entities.Employees;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using MicroERP.Domin.Identity;
using MicroERP.Persistence;

namespace MicroERP.ConcurrencyTests;

public static class SeedHelper
{
    private static int _sequence;

    public static string NextTag() =>
        $"r1l2e{Interlocked.Increment(ref _sequence):D4}{Guid.NewGuid():N}"[..12];

    public static string NextPhone() =>
        $"9{Interlocked.Increment(ref _sequence):D9}";

    public static async Task EnsureEmployeePermissionGroupAsync(
        ApplicationDbContext context)
    {
        var exists = await context.PermissionGroups.AnyAsync(
            x => x.Key == "Employee");

        if (!exists)
        {
            context.PermissionGroups.Add(new PermissionGroup
            {
                Key = "Employee",
                Name = "Employee",
                IsSystem = true,
                IsRequired = true
            });

            await context.SaveChangesAsync();
        }
    }

    public static async Task<ApplicationUser> CreateUserAsync(
        ApplicationDbContext context,
        string tag)
    {
        var user = new ApplicationUser
        {
            UserName = $"u-{tag}",
            FullName = $"R1L2E User {tag}",
            IsActive = true
        };

        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    public static async Task<Department> CreateDepartmentAsync(
        ApplicationDbContext context,
        string tag)
    {
        var department = new Department
        {
            Code = $"D{tag}",
            NameAr = $"Dept {tag}",
            NameEn = $"Dept {tag}",
            HasManager = false
        };

        context.Departments.Add(department);
        await context.SaveChangesAsync();
        return department;
    }

    public static async Task<Position> CreatePositionAsync(
        ApplicationDbContext context,
        string tag,
        PositionAssignmentType assignmentType)
    {
        var position = new Position
        {
            Code = $"P{tag}",
            NameAr = $"Pos {tag}",
            NameEn = $"Pos {tag}",
            AssignmentType = assignmentType
        };

        context.Positions.Add(position);
        await context.SaveChangesAsync();
        return position;
    }

    public static async Task<Employee> CreateEmployeeAsync(
        ApplicationDbContext context,
        Department department,
        Position? position,
        string tag)
    {
        var user = await CreateUserAsync(context, tag);

        var employee = new Employee
        {
            UserId = user.Id,
            DepartmentId = department.Id,
            PositionId = position?.Id,
            Phone = NextPhone(),
            Salary = 1000m,
            HireDate = DateTime.UtcNow.AddDays(-30),
            Status = EmployeeStatus.Active
        };

        context.Employees.Add(employee);
        await context.SaveChangesAsync();
        return employee;
    }

    public static async Task<JobVacancy> CreateVacancyAsync(
        ApplicationDbContext context,
        Department department,
        Position position,
        int numberOfOpenings,
        string tag)
    {
        var vacancy = new JobVacancy
        {
            Code = $"V{tag}",
            TitleAr = $"Vacancy {tag}",
            TitleEn = $"Vacancy {tag}",
            DepartmentId = department.Id,
            PositionId = position.Id,
            NumberOfOpenings = numberOfOpenings,
            EmploymentType = EmploymentType.FullTime,
            Status = VacancyStatus.Published,
            PublishedOn = DateTime.UtcNow.AddDays(-7)
        };

        context.JobVacancies.Add(vacancy);
        await context.SaveChangesAsync();
        return vacancy;
    }

    public static async Task<int> CreateOfferApplicationAsync(
        ApplicationDbContext context,
        JobVacancy vacancy,
        string tag)
    {
        var user = await CreateUserAsync(context, tag);

        var candidate = new Candidate
        {
            FullName = $"Candidate {tag}",
            Phone = NextPhone(),
            Source = CandidateSource.Direct,
            UserId = user.Id
        };

        context.Candidates.Add(candidate);
        await context.SaveChangesAsync();

        var application = new JobApplication
        {
            JobVacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            Status = ApplicationStatus.Offer,
            AppliedOn = DateTime.UtcNow.AddDays(-3)
        };

        context.JobApplications.Add(application);
        await context.SaveChangesAsync();

        var offer = new JobOffer
        {
            JobApplicationId = application.Id,
            Salary = 5000m,
            StartDate = DateTime.UtcNow.AddDays(7),
            Status = OfferStatus.Accepted
        };

        context.JobOffers.Add(offer);
        await context.SaveChangesAsync();

        return application.Id;
    }

    public static async Task<int> CreateHiredApplicationAsync(
        ApplicationDbContext context,
        JobVacancy vacancy,
        string tag)
    {
        var user = await CreateUserAsync(context, tag);

        var candidate = new Candidate
        {
            FullName = $"Hired Candidate {tag}",
            Phone = NextPhone(),
            Source = CandidateSource.Direct,
            UserId = user.Id
        };

        context.Candidates.Add(candidate);
        await context.SaveChangesAsync();

        var application = new JobApplication
        {
            JobVacancyId = vacancy.Id,
            CandidateId = candidate.Id,
            Status = ApplicationStatus.Hired,
            AppliedOn = DateTime.UtcNow.AddDays(-10),
            HiredOn = DateTime.UtcNow.AddDays(-1),
            HireSalary = 4000m
        };

        context.JobApplications.Add(application);
        await context.SaveChangesAsync();

        return application.Id;
    }

    public static async Task SoftDeleteEmployeeAsync(
        ApplicationDbContext context,
        int employeeId)
    {
        var employee = await context.Employees
            .IgnoreQueryFilters()
            .FirstAsync(x => x.Id == employeeId);

        employee.IsDeleted = true;
        await context.SaveChangesAsync();
    }

    public static async Task<int> HiredCountAsync(
        ApplicationDbContext context,
        int vacancyId) =>
        await context.JobApplications.CountAsync(
            x => x.JobVacancyId == vacancyId &&
                 x.Status == ApplicationStatus.Hired);

    public static async Task<int> OccupantCountAsync(
        ApplicationDbContext context,
        int positionId,
        int? departmentId = null)
    {
        return await context.Employees.CountAsync(
            x => x.PositionId == positionId &&
                 (departmentId == null ||
                  x.DepartmentId == departmentId));
    }

    public static async Task<Employee?> FreshEmployeeAsync(
        ApplicationDbContext context,
        int employeeId) =>
        await context.Employees.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == employeeId);

    public static async Task<Position?> FreshPositionAsync(
        ApplicationDbContext context,
        int positionId) =>
        await context.Positions.AsNoTracking().FirstOrDefaultAsync(
            x => x.Id == positionId);
}
