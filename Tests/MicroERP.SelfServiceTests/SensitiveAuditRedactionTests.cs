using System.Text.Json;
using MicroERP.Application.Common.Utils;
using MicroERP.Domain.Audit;
using MicroERP.Infrastructure.Services;
using MicroERP.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MicroERP.SelfServiceTests;

/// <summary>
/// Bank identifiers must never be stored raw in new audit rows and must be
/// redacted when historical rows are read. Historical rows are intentionally
/// not modified; only the read projection is redacted.
/// </summary>
public sealed class SensitiveAuditRedactorTests
{
    [Fact]
    public void SerializeRedacted_RedactsTopLevelIdentifiers()
    {
        var json = SensitiveAuditRedactor.SerializeRedacted(new
        {
            AccountNumber = "1111222233334444",
            IBAN = "JO94CBJO0010000000000131000302",
            BankName = "Test Bank"
        });

        Assert.NotNull(json);
        Assert.DoesNotContain("1111222233334444", json);
        Assert.DoesNotContain("JO94CBJO0010000000000131000302", json);
        Assert.Contains("4444", json); // last four preserved
        Assert.Contains("0302", json);
        Assert.Contains("\"BankName\":\"Test Bank\"", json);
    }

    [Fact]
    public void RedactJson_RedactsNestedObjectsAndArrays()
    {
        const string raw =
            "{\"employeeId\":7,\"bank\":{\"accountNumber\":\"1111222233334444\"," +
            "\"iban\":\"JO94CBJO0010000000000131000302\"}," +
            "\"accounts\":[{\"accountNumber\":\"5555666677778888\"}," +
            "{\"iban\":\"JO94CBJO0010000000000131000999\"}]," +
            "\"note\":\"keep me\"}";

        var redacted = SensitiveAuditRedactor.RedactJson(raw);

        Assert.NotNull(redacted);
        Assert.DoesNotContain("1111222233334444", redacted);
        Assert.DoesNotContain("JO94CBJO0010000000000131000302", redacted);
        Assert.DoesNotContain("5555666677778888", redacted);
        Assert.DoesNotContain("JO94CBJO0010000000000131000999", redacted);
        Assert.Contains("4444", redacted);
        Assert.Contains("8888", redacted);
        Assert.Contains("\"note\":\"keep me\"", redacted);
        Assert.Contains("\"employeeId\":7", redacted);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RedactJson_BlankInput_IsReturnedUnchanged(string value)
    {
        Assert.Equal(value, SensitiveAuditRedactor.RedactJson(value));
    }

    [Fact]
    public void RedactJson_MalformedPayload_NeverEchoesRawValue()
    {
        var redacted = SensitiveAuditRedactor.RedactJson(
            "{\"accountNumber\":\"1111222233334444\"");

        Assert.Equal("[REDACTED]", redacted);
    }
}

public sealed class AuditServiceRedactionTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly AuditService _auditService;

    public AuditServiceRedactionTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"audit-redaction-{Guid.NewGuid()}")
            .Options;

        _context = new ApplicationDbContext(options);

        _auditService = new AuditService(
            _context,
            new HttpContextAccessor(),
            new FakeCurrentUser());
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Fact]
    public async Task LogAsync_PersistsRedactedValues()
    {
        await _auditService.LogAsync(
            AuditActions.Create,
            "EmployeeBankAccount",
            "1",
            oldValues: null,
            newValues: new
            {
                AccountNumber = "1111222233334444",
                IBAN = "JO94CBJO0010000000000131000302",
                Nested = new
                {
                    AccountNumber = "5555666677778888"
                },
                Rows = new[]
                {
                    new { Iban = "JO94CBJO0010000000000131000999" }
                }
            });

        var stored = await _context.AuditLogs
            .AsNoTracking()
            .SingleAsync();

        Assert.NotNull(stored.NewValues);
        Assert.DoesNotContain("1111222233334444", stored.NewValues);
        Assert.DoesNotContain("JO94CBJO0010000000000131000302", stored.NewValues);
        Assert.DoesNotContain("5555666677778888", stored.NewValues);
        Assert.DoesNotContain("JO94CBJO0010000000000131000999", stored.NewValues);
    }

    [Fact]
    public async Task GetByIdAsync_RedactsHistoricalRowsWithoutChangingThem()
    {
        const string rawOld =
            "{\"accountNumber\":\"1111222233334444\",\"bankName\":\"Old Bank\"}";
        const string rawNew =
            "{\"bank\":{\"accountNumber\":\"5555666677778888\"}," +
            "\"iban\":\"JO94CBJO0010000000000131000302\"," +
            "\"isPrimary\":true}";

        var audit = new AuditLog
        {
            Action = AuditActions.Update,
            EntityName = "EmployeeBankAccount",
            EntityId = "42",
            OldValues = rawOld,
            NewValues = rawNew
        };

        _context.AuditLogs.Add(audit);
        await _context.SaveChangesAsync();

        var result = await _auditService.GetByIdAsync(audit.Id);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Data);

        Assert.DoesNotContain(
            "1111222233334444",
            result.Data!.OldValues);
        Assert.DoesNotContain(
            "5555666677778888",
            result.Data.NewValues);
        Assert.DoesNotContain(
            "JO94CBJO0010000000000131000302",
            result.Data.NewValues);

        // Unrelated audit content is preserved.
        Assert.Contains("Old Bank", result.Data.OldValues);
        Assert.Contains("\"isPrimary\":true", result.Data.NewValues);

        // The historical row itself is untouched (no backfill).
        var persisted = await _context.AuditLogs
            .AsNoTracking()
            .SingleAsync(x => x.Id == audit.Id);

        Assert.Equal(rawOld, persisted.OldValues);
        Assert.Equal(rawNew, persisted.NewValues);
    }

    [Fact]
    public async Task GetByIdAsync_MalformedHistoricalPayload_IsRedacted()
    {
        var audit = new AuditLog
        {
            Action = AuditActions.Create,
            EntityName = "EmployeeBankAccount",
            EntityId = "43",
            NewValues = "{\"accountNumber\":\"1111222233334444\""
        };

        _context.AuditLogs.Add(audit);
        await _context.SaveChangesAsync();

        var result = await _auditService.GetByIdAsync(audit.Id);

        Assert.True(result.Success, result.Message);
        Assert.Equal("[REDACTED]", result.Data!.NewValues);
    }

    [Fact]
    public async Task GetByEmployeeIdAsync_IncludesBankAccountTimeline()
    {
        var user = new MicroERP.Domin.Identity.ApplicationUser
        {
            Id = "timeline-user",
            UserName = "timeline-user",
            FullName = "Timeline Employee"
        };

        var employee = new MicroERP.Domin.Entities.Employees.Employee
        {
            Phone = "0500000000",
            Salary = 1000m,
            HireDate = new DateTime(2024, 1, 1),
            UserId = user.Id,
            User = user,
            IsActive = true
        };

        _context.Employees.Add(employee);
        await _context.SaveChangesAsync();

        var account = new MicroERP.Domin.Entities.Payrolls.EmployeeBankAccount
        {
            EmployeeId = employee.Id,
            BankName = "Test Bank",
            AccountNumber = "1111222233334444",
            IsActive = true
        };

        _context.EmployeeBankAccounts.Add(account);
        await _context.SaveChangesAsync();

        _context.AuditLogs.Add(new AuditLog
        {
            Action = AuditActions.Create,
            EntityName = "EmployeeBankAccount",
            EntityId = account.Id.ToString(),
            NewValues = JsonSerializer.Serialize(new
            {
                AccountNumber = "1111222233334444"
            })
        });

        _context.AuditLogs.Add(new AuditLog
        {
            Action = AuditActions.Create,
            EntityName = "UnrelatedEntity",
            EntityId = "999",
            NewValues = "{}"
        });

        await _context.SaveChangesAsync();

        var result = await _auditService.GetByEmployeeIdAsync(employee.Id);

        Assert.True(result.Success, result.Message);
        var entry = Assert.Single(result.Data!.Items);
        Assert.Equal("EmployeeBankAccount", entry.EntityName);
        Assert.Equal(account.Id.ToString(), entry.EntityId);
    }
}
