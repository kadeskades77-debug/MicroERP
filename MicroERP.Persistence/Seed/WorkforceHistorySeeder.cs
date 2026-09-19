using MicroERP.Domin.Entities.Employees;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Seed;

public static class WorkforceHistorySeeder
{
    public static async Task SeedAsync(ApplicationDbContext context)
    {
        var seedData = new List<(int Year, int Month, int EmployeeCount)>
        {
            (2023, 1, 42), (2023, 2, 43), (2023, 3, 44), (2023, 4, 45),
            (2023, 5, 46), (2023, 6, 47), (2023, 7, 48), (2023, 8, 49),
            (2023, 9, 50), (2023, 10, 51), (2023, 11, 52), (2023, 12, 53),

            (2024, 1, 57), (2024, 2, 58), (2024, 3, 59), (2024, 4, 60),
            (2024, 5, 61), (2024, 6, 62), (2024, 7, 63), (2024, 8, 64),
            (2024, 9, 65), (2024, 10, 66), (2024, 11, 67), (2024, 12, 68),

            (2025, 1, 71), (2025, 2, 72), (2025, 3, 73), (2025, 4, 74),
            (2025, 5, 75), (2025, 6, 76), (2025, 7, 77), (2025, 8, 78),
            (2025, 9, 79), (2025, 10, 80), (2025, 11, 81), (2025, 12, 82),

            (2026, 1, 86), (2026, 2, 87), (2026, 3, 88), (2026, 4, 89),
            (2026, 5, 90), (2026, 6, 91), (2026, 7, 92), (2026, 8, 93)
        };

        foreach (var (year, month, employeeCount) in seedData)
        {
            var exists = await context.WorkforceHistories
                .AnyAsync(x => x.Year == year && x.Month == month);

            if (!exists)
            {
                context.WorkforceHistories.Add(new WorkforceHistory
                {
                    Year = year,
                    Month = month,
                    EmployeeCount = employeeCount
                });
            }
        }

        await context.SaveChangesAsync();
    }
}
