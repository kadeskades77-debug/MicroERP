using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Features.Audit.DTOs;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.DTOs;
using MicroERP.Application.Features.Leaves.LeavePolicies.Recalculation.Validators;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MicroERP.LeavePolicyTests;

// OD-16: real SQL Server transactional tests. Follows the exact
// proven pattern of MicroERP.ConcurrencyTests.TestInfrastructure
// (drop/create an isolated LocalDB database, EnsureCreated, dispose
// drops the database) with a DEDICATED database name so the main
// application database (MicroERP) is never touched.
// (xunit 2.9.3 seals CollectionDefinitionAttribute; a class fixture
// needs no collection definition, so the test class is grouped by
// name only.)
public sealed class TestCurrentUserService : ICurrentUserService
{
    public string? UserId { get; set; }

    public string? UserName { get; set; }

    public bool IsAuthenticated => UserId != null;
}

public sealed class W4RecalcSqlFixture : IDisposable
{
    public const string DatabaseName = "MicroERP_W4Recalc_Test";

    public static readonly string ConnectionString =
        $"Server=(localdb)\\MSSQLLocalDB;Database={DatabaseName};" +
        "Trusted_Connection=True;TrustServerCertificate=True;" +
        "Connect Timeout=60";

    private const string MasterConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=master;" +
        "Trusted_Connection=True;TrustServerCertificate=True;" +
        "Connect Timeout=60";

    private readonly ServiceProvider _provider;

    public DbContextOptions<ApplicationDbContext> Options { get; }

    public TestCurrentUserService CurrentUser { get; }

    public W4RecalcSqlFixture()
    {
        DropDatabase();

        Options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        CurrentUser = new TestCurrentUserService
        {
            UserId = "w4-recalc-sql-user",
            UserName = "w4-recalc-sql-user"
        };

        using (var context = new ApplicationDbContext(Options, CurrentUser))
        {
            context.Database.EnsureCreated();

            // AuditLog.User foreign key safety: the executing user used
            // by the recalculation service must exist in this database.
            if (!context.Users.Any(x => x.Id == CurrentUser.UserId))
            {
                context.Users.Add(new ApplicationUser
                {
                    Id = CurrentUser.UserId!,
                    UserName = CurrentUser.UserName,
                    FullName = "W4 Recalculation SQL Test User",
                    IsActive = true
                });

                context.SaveChanges();
            }
        }

        // Real service graph (real AuditService shares the scoped
        // DbContext with the system under test, exactly as in DI).
        var services = new ServiceCollection();

        services.AddHttpContextAccessor();
        services.AddSingleton<ICurrentUserService>(CurrentUser);
        services.AddScoped<ApplicationDbContext>(
            sp => new ApplicationDbContext(
                Options,
                sp.GetRequiredService<ICurrentUserService>()));
        services.AddScoped<IApplicationDbContext>(
            sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IValidator<RecalculationApplyDto>,
            RecalculationApplyDtoValidator>();

        _provider = services.BuildServiceProvider();
    }

    public IServiceScope CreateScope() => _provider.CreateScope();

    public void Dispose()
    {
        _provider.Dispose();

        SqlConnection.ClearAllPools();

        DropDatabase();
    }

    private static void DropDatabase()
    {
        using var connection = new SqlConnection(MasterConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText =
            "IF DB_ID(N'" + DatabaseName + "') IS NOT NULL " +
            "BEGIN " +
            "ALTER DATABASE [" + DatabaseName + "] " +
            "SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            "DROP DATABASE [" + DatabaseName + "]; " +
            "END";

        command.ExecuteNonQuery();
    }
}

// Injected failure used by the OD-14 rollback test: the summary audit
// write fails INSIDE the recalculation transaction, forcing a full
// rollback of already-saved balance updates. The failure audit of the
// service's fresh-scope path still uses the real AuditService.
public sealed class ThrowingAuditService : IAuditService
{
    public Task LogAsync(
        string action,
        string entityName,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException(
            "Forced audit failure (OD-14 rollback test).");
    }

    public Task<Result<PagedResult<AuditLogDto>>> GetAllAsync(
        AuditLogFilterDto dto) =>
        throw new NotSupportedException();

    public Task<Result<AuditLogDetailsDto>> GetByIdAsync(int id) =>
        throw new NotSupportedException();

    public Task<Result<PagedResult<AuditLogDto>>> GetByEmployeeIdAsync(
        int employeeId,
        int pageNumber = 1,
        int pageSize = 20) =>
        throw new NotSupportedException();

    public Task<Result<PagedResult<AuditLogDto>>> GetByUserIdAsync(
        string userId,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
