using MicroERP.Application.Common.Interfaces;
using MicroERP.Domin.Entities.Recruitment;
using MicroERP.Domin.Enums;
using Microsoft.EntityFrameworkCore;

namespace MicroERP.Persistence.Seed;

public static class JobVacancySeeder
{
    private const string RequiredServerMarker = @"(localdb)\MSSQLLocalDB";
    private const string RequiredDatabaseMarker = "Database=MicroERP";

    public static async Task<(int Inserted, int Skipped)> SeedAsync(
        IApplicationDbContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString =
            context.Database.GetConnectionString() ?? string.Empty;

        var isLocalDb =
            connectionString.Contains(
                RequiredServerMarker,
                StringComparison.OrdinalIgnoreCase);

        var isMicroErp =
            connectionString.Contains(
                RequiredDatabaseMarker,
                StringComparison.OrdinalIgnoreCase);

        if (!isLocalDb || !isMicroErp)
        {
            throw new InvalidOperationException(
                "JobVacancySeeder refusing to run: the resolved connection " +
                "is not the confirmed local development database " +
                "(localdb)\\MSSQLLocalDB, Database=MicroERP.");
        }

        var definitions = BuildVacancies();

        var codes = definitions.Select(x => x.Code).ToList();

        var existingCodes =
            await context.JobVacancies
                .IgnoreQueryFilters()
                .Where(x => codes.Contains(x.Code))
                .Select(x => x.Code)
                .ToListAsync(cancellationToken);

        var existing =
            existingCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var inserted = 0;
        var skipped = 0;

        foreach (var definition in definitions)
        {
            if (existing.Contains(definition.Code))
            {
                skipped++;
                continue;
            }

            context.JobVacancies.Add(definition);
            inserted++;
        }

        if (inserted > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return (inserted, skipped);
    }

    private static List<JobVacancy> BuildVacancies()
    {
        var now = DateTime.UtcNow;

        return new List<JobVacancy>
        {
            new()
            {
                Code = "SEED-HR-001",
                TitleAr = "أخصائي موارد بشرية",
                TitleEn = "Human Resources Specialist",
                DescriptionAr = "مسؤول عن تنفيذ عمليات دورة حياة الموظفين " +
                    "تشمل التوظيف والإعداد والتدريب وتطوير سياسات الموارد " +
                    "البشرية والمحافظة على سجلات الموظفين بمتوافقة مع " +
                    "الأنظمة واللوائح الداخلية.",
                DescriptionEn = "Responsible for employee lifecycle operations " +
                    "including recruitment, onboarding, training, HR policy " +
                    "development, and maintaining employee records in " +
                    "compliance with internal regulations.",
                Requirements = "Bachelor's degree in Human Resources, Business " +
                    "Administration, or a related field. 2+ years of HR " +
                    "experience. Strong knowledge of labor regulations. " +
                    "Excellent communication and organizational skills.",
                DepartmentId = 2,
                PositionId = 2,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 1,
                Location = "Riyadh",
                MinSalary = 8000m,
                MaxSalary = 12000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-7),
                ExpiresOn = now.AddDays(60)
            },
            new()
            {
                Code = "SEED-FIN-001",
                TitleAr = "محاسب",
                TitleEn = "Accountant",
                DescriptionAr = "مسؤولة عن تسجيل القيود اليومية ومراجعة " +
                    "الحسابات وإعداد القوائم المالية والتصريحات الضريبية " +
                    "ودعم عمليات الإقفال الشهري والسنوي.",
                DescriptionEn = "Responsible for recording daily journal " +
                    "entries, reconciling accounts, preparing financial " +
                    "statements and tax filings, and supporting monthly " +
                    "and year-end closing processes.",
                Requirements = "Bachelor's degree in Accounting or Finance. " +
                    "3+ years of accounting experience. Proficiency in ERP " +
                    "systems and Microsoft Excel. Knowledge of Saudi tax " +
                    "regulations is a plus.",
                DepartmentId = 4,
                PositionId = 3,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 2,
                Location = "Riyadh",
                MinSalary = 9000m,
                MaxSalary = 14000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-10),
                ExpiresOn = now.AddDays(45)
            },
            new()
            {
                Code = "SEED-FIN-002",
                TitleAr = "محاسب رواتب",
                TitleEn = "Payroll Accountant",
                DescriptionAr = "مسؤولة عن تجهيز واعتماد دفعات الرواتب " +
                    " الشهرية ومطابقة بيانات الحضور والخصومات والإضافات " +
                    "مع إدارة الرواتب وضمان الدقة والسرية التامة.",
                DescriptionEn = "Responsible for preparing and approving " +
                    "monthly payroll runs, reconciling attendance, " +
                    "deductions, and addition data with payroll " +
                    "administration, ensuring accuracy and full " +
                    "confidentiality.",
                Requirements = "Bachelor's degree in Accounting. 2+ years " +
                    "of payroll experience. Strong attention to detail. " +
                    "Familiarity with labor law and end-of-service " +
                    "benefits calculations.",
                DepartmentId = 4,
                PositionId = 3,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 1,
                Location = "Riyadh",
                MinSalary = 8500m,
                MaxSalary = 12500m,
                Status = VacancyStatus.Draft,
                PublishedOn = null,
                ExpiresOn = null
            },
            new()
            {
                Code = "SEED-IT-001",
                TitleAr = "مطور برمجيات أول",
                TitleEn = "Senior Software Developer",
                DescriptionAr = "مسؤول عن تصميم وتطوير حلول برمجية " +
                    "موثوقة وقابلة للتوسع، وقيادة مراجعات الشيفرة، " +
                    "وتحسين أداء الأنظمة، ودعم فرق التطوير فنياً.",
                DescriptionEn = "Responsible for designing and building " +
                    "reliable, scalable software solutions, leading code " +
                    "reviews, improving system performance, and providing " +
                    "technical guidance to development teams.",
                Requirements = "Bachelor's degree in Computer Science or " +
                    "related field. 5+ years of software development " +
                    "experience. Proficiency in .NET and modern web " +
                    "technologies. Strong problem-solving skills.",
                DepartmentId = 10,
                PositionId = 1,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 2,
                Location = "Riyadh (Hybrid)",
                MinSalary = 16000m,
                MaxSalary = 24000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-5),
                ExpiresOn = now.AddDays(90)
            },
            new()
            {
                Code = "SEED-IT-002",
                TitleAr = "مشرف الدعم التقني",
                TitleEn = "IT Support Supervisor",
                DescriptionAr = "مسؤول عن الإشراف على فريق الدعم التقني " +
                    "ومتابعة تذاكر المستخدمين، وضمان استمرارية " +
                    "الخدمات التقنية، وإدارة الأصول والتجهيزات " +
                    "الإلكترونية.",
                DescriptionEn = "Responsible for supervising the technical " +
                    "support team, managing user tickets, ensuring " +
                    "continuity of IT services, and administering " +
                    "technology assets and equipment.",
                Requirements = "Bachelor's degree in Information Technology " +
                    "or related field. 4+ years of IT support experience. " +
                    "Experience with ticketing systems and network " +
                    "fundamentals. Leadership skills.",
                DepartmentId = 10,
                PositionId = 5,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 1,
                Location = "Riyadh",
                MinSalary = 12000m,
                MaxSalary = 17000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-3),
                ExpiresOn = now.AddDays(60)
            },
            new()
            {
                Code = "SEED-IT-003",
                TitleAr = "متدرّب هندسة البرمجيات",
                TitleEn = "Software Engineering Intern",
                DescriptionAr = "برنامج تدريب عملي لطلبة الجامعات في " +
                    "تطوير البرمجيات، يشمل المشاركة في مشاريع حقيقية " +
                    "وتعلم أفضل ممارسات الهندسة البرمجية ضمن بيئة " +
                    "دعمية تعليمية.",
                DescriptionEn = "A practical training program for university " +
                    "students in software development, including " +
                    "participation in real projects and learning software " +
                    "engineering best practices in a supportive " +
                    "learning environment.",
                Requirements = "Currently enrolled in a Computer Science or " +
                    "related bachelor's program. Basic knowledge of " +
                    "programming concepts. Willingness to learn. " +
                    "Available full-time during the internship period.",
                DepartmentId = 10,
                PositionId = 1,
                EmploymentType = EmploymentType.Internship,
                NumberOfOpenings = 2,
                Location = "Riyadh",
                MinSalary = 3000m,
                MaxSalary = 5000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-2),
                ExpiresOn = now.AddDays(30)
            },
            new()
            {
                Code = "SEED-SAL-001",
                TitleAr = "مشرف المبيعات",
                TitleEn = "Sales Supervisor",
                DescriptionAr = "مسؤول عن قيادة فريق المبيعات وتحقيق " +
                    "الأهداف الشهرية، وبناء علاقات قوية مع العملاء، " +
                    "ومتابعة فرص البيع وتطوير استراتيجيات النمو.",
                DescriptionEn = "Responsible for leading the sales team " +
                    "and achieving monthly targets, building strong " +
                    "client relationships, tracking sales opportunities, " +
                    "and developing growth strategies.",
                Requirements = "Bachelor's degree in Business Administration " +
                    "or related field. 4+ years of sales experience with " +
                    "proven target achievement. Excellent negotiation and " +
                    "leadership skills.",
                DepartmentId = 1,
                PositionId = 5,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 2,
                Location = "Riyadh",
                MinSalary = 11000m,
                MaxSalary = 16000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-6),
                ExpiresOn = now.AddDays(45)
            },
            new()
            {
                Code = "SEED-SAL-002",
                TitleAr = "مدير المبيعات",
                TitleEn = "Sales Manager",
                DescriptionAr = "مسؤول عن تخطيط وتنفيذ استراتيجية المبيعات " +
                    "على مستوى الإدارة، وإدارة علاقات العملاء الاستراتيجيين، " +
                    "وإعداد التقارير الدورية وتقديم التوصيات للقيادة.",
                DescriptionEn = "Responsible for planning and executing the " +
                    "sales strategy at the department level, managing " +
                    "strategic client relationships, preparing periodic " +
                    "reports, and providing recommendations to leadership.",
                Requirements = "Bachelor's degree in Business Administration " +
                    "or related field. 6+ years of sales experience with " +
                    "3+ years in a managerial role. Strong analytical and " +
                    "people-management skills.",
                DepartmentId = 1,
                PositionId = 4,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 1,
                Location = "Riyadh",
                MinSalary = 18000m,
                MaxSalary = 25000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-8),
                ExpiresOn = now.AddDays(60)
            },
            new()
            {
                Code = "SEED-OPS-001",
                TitleAr = "مشرف العمليات",
                TitleEn = "Operations Supervisor",
                DescriptionAr = "مسؤول عن الإشراف على العمليات اليومية " +
                    "وتحسين سير العمل، وضمان كفاءة العمليات التشغيلية، " +
                    "ومتابعة مؤشرات الأداء وتنسيق الفرق المختلفة.",
                DescriptionEn = "Responsible for overseeing daily operations " +
                    "and improving workflows, ensuring operational " +
                    "efficiency, monitoring performance indicators, and " +
                    "coordinating between different teams.",
                Requirements = "Bachelor's degree in Operations Management, " +
                    "Business Administration, or related field. 4+ years " +
                    "of operations experience. Strong organizational and " +
                    "problem-solving skills.",
                DepartmentId = 6,
                PositionId = 5,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 2,
                Location = "Riyadh",
                MinSalary = 10000m,
                MaxSalary = 15000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-4),
                ExpiresOn = now.AddDays(75)
            },
            new()
            {
                Code = "SEED-OPS-002",
                TitleAr = "منسّق العمليات",
                TitleEn = "Operations Coordinator",
                DescriptionAr = "مسؤول عن تنسيق الأنشطة التشغيلية اليومية " +
                    "وتتبع المهام وجدولة المواعيد ودعم فرق العمليات " +
                    "في تحقيق أهدافها بكفاءة.",
                DescriptionEn = "Responsible for coordinating day-to-day " +
                    "operational activities, tracking tasks, scheduling " +
                    "appointments, and supporting operations teams in " +
                    "achieving their goals efficiently.",
                Requirements = "Diploma or bachelor's degree in a related " +
                    "field. 2+ years of coordination or administrative " +
                    "experience. Excellent multitasking and communication " +
                    "skills.",
                DepartmentId = 6,
                PositionId = 5,
                EmploymentType = EmploymentType.PartTime,
                NumberOfOpenings = 1,
                Location = "Riyadh",
                MinSalary = 6000m,
                MaxSalary = 9000m,
                Status = VacancyStatus.Closed,
                PublishedOn = now.AddDays(-60),
                ClosedOn = now.AddDays(-15),
                ExpiresOn = null
            },
            new()
            {
                Code = "SEED-MKT-001",
                TitleAr = "مشرف التسويق",
                TitleEn = "Marketing Supervisor",
                DescriptionAr = "مسؤول عن تخطيط الحملات التسويقية وإدارة " +
                    "الحضور الرقمي للعلامة التجارية، وقياس أداء " +
                    "الحملات وإعداد التقارير التسويقية الدورية.",
                DescriptionEn = "Responsible for planning marketing campaigns, " +
                    "managing the brand's digital presence, measuring " +
                    "campaign performance, and preparing periodic " +
                    "marketing reports.",
                Requirements = "Bachelor's degree in Marketing or related " +
                    "field. 4+ years of marketing experience. Experience " +
                    "with digital marketing channels and analytics tools. " +
                    "Creative thinking skills.",
                DepartmentId = 5,
                PositionId = 5,
                EmploymentType = EmploymentType.Contract,
                NumberOfOpenings = 1,
                Location = "Riyadh (Hybrid)",
                MinSalary = 11000m,
                MaxSalary = 16000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-9),
                ExpiresOn = now.AddDays(60)
            },
            new()
            {
                Code = "SEED-CSR-001",
                TitleAr = "مشرف خدمة العملاء",
                TitleEn = "Customer Service Supervisor",
                DescriptionAr = "مسؤول عن الإشراف على فريق خدمة العملاء " +
                    "ومتابعة جودة الخدمة ومعالجة الشكاوى المعقدة، " +
                    "وتطوير إجراءات تحسين تجربة العملاء.",
                DescriptionEn = "Responsible for supervising the customer " +
                    "service team, monitoring service quality, handling " +
                    "complex complaints, and developing procedures to " +
                    "improve the customer experience.",
                Requirements = "Bachelor's degree in a related field. 4+ " +
                    "years of customer service experience with 2+ years " +
                    "in a supervisory role. Excellent interpersonal and " +
                    "conflict-resolution skills.",
                DepartmentId = 11,
                PositionId = 5,
                EmploymentType = EmploymentType.FullTime,
                NumberOfOpenings = 2,
                Location = "Riyadh",
                MinSalary = 9500m,
                MaxSalary = 14000m,
                Status = VacancyStatus.Published,
                PublishedOn = now.AddDays(-11),
                ExpiresOn = now.AddDays(45)
            }
        };
    }
}
