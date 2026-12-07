using System.Text.RegularExpressions;
using FluentValidation;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Common.Models;
using MicroERP.Application.Common.Utils;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Employees.Interfaces;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Interfaces;
using EmployeeBankAccountEntity =
    MicroERP.Domin.Entities.Payrolls.EmployeeBankAccount;
    using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Services;

public class EmployeeBankAccountService : IEmployeeBankAccountService
{
    private const int UniqueIndexViolationNumber = 2601;
    private const int UniqueConstraintViolationNumber = 2627;

    private readonly IApplicationDbContext _context;
    private readonly IAuditService _auditService;
    private readonly IEmployeeQueries _employeeQueries;
    private readonly IValidator<CreateEmployeeBankAccountDto> _createValidator;
    private readonly IValidator<UpdateEmployeeBankAccountDto> _updateValidator;

    public EmployeeBankAccountService(
        IApplicationDbContext context,
        IAuditService auditService,
        IEmployeeQueries employeeQueries,
        IValidator<CreateEmployeeBankAccountDto> createValidator,
        IValidator<UpdateEmployeeBankAccountDto> updateValidator)
    {
        _context = context;
        _auditService = auditService;
        _employeeQueries = employeeQueries;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    public async Task<Result<List<EmployeeBankAccountDto>>> GetByEmployeeIdAsync(
        int employeeId,
        CancellationToken cancellationToken = default)
    {
        if (!await EmployeeExistsAsync(employeeId, cancellationToken))
        {
            return Result<List<EmployeeBankAccountDto>>.Failure(
                "Employee not found.");
        }

        var accounts =
            await _context.EmployeeBankAccounts
                .AsNoTracking()
                .Where(x => x.EmployeeId == employeeId)
                .OrderByDescending(x => x.IsPrimary)
                .ThenByDescending(x => x.IsActive)
                .ThenBy(x => x.Id)
                .ToListAsync(cancellationToken);

        return Result<List<EmployeeBankAccountDto>>.Succeeded(
            accounts.Select(ToDto).ToList());
    }

    public async Task<Result<EmployeeBankAccountDto>> GetByIdAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default)
    {
        if (!await EmployeeExistsAsync(employeeId, cancellationToken))
        {
            return Result<EmployeeBankAccountDto>.Failure(
                "Employee not found.");
        }

        var account =
            await FindAccountAsync(
                employeeId,
                id,
                cancellationToken);

        if (account is null)
        {
            return Result<EmployeeBankAccountDto>.Failure(
                "Bank account not found.");
        }

        return Result<EmployeeBankAccountDto>.Succeeded(
            ToDto(account));
    }

    public async Task<Result<EmployeeBankAccountDto>> CreateAsync(
        int employeeId,
        CreateEmployeeBankAccountDto dto,
        CancellationToken cancellationToken = default)
    {
        var validation =
            await _createValidator.ValidateAsync(
                dto,
                cancellationToken);

        if (!validation.IsValid)
        {
            return Result<EmployeeBankAccountDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    validation.Errors.Select(x => x.ErrorMessage)));
        }

        if (!await EmployeeExistsAsync(employeeId, cancellationToken))
        {
            return Result<EmployeeBankAccountDto>.Failure(
                "Employee not found.");
        }

        var duplicateMessage =
            await FindDuplicateMessageAsync(
                employeeId,
                excludeAccountId: null,
                dto.BankName,
                dto.AccountNumber,
                dto.IBAN,
                cancellationToken);

        if (duplicateMessage is not null)
        {
            return Result<EmployeeBankAccountDto>.Failure(
                duplicateMessage);
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            if (dto.IsPrimary)
            {
                var others =
                    await _context.EmployeeBankAccounts
                        .Where(x =>
                            x.EmployeeId == employeeId &&
                            x.IsPrimary)
                        .ToListAsync(cancellationToken);

                foreach (var other in others)
                {
                    other.IsPrimary = false;
                }
            }

            var account =
                new EmployeeBankAccountEntity
                {
                    EmployeeId = employeeId,
                    BankName = dto.BankName.Trim(),
                    BranchName =
                        string.IsNullOrWhiteSpace(dto.BranchName)
                            ? null
                            : dto.BranchName.Trim(),
                    AccountNumber = dto.AccountNumber.Trim(),
                    IBAN =
                        string.IsNullOrWhiteSpace(dto.IBAN)
                            ? null
                            : dto.IBAN.Trim(),
                    IsPrimary = dto.IsPrimary,
                    IsActive = true
                };

            await _context.EmployeeBankAccounts
                .AddAsync(account, cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                "Create",
                "EmployeeBankAccount",
                account.Id.ToString(),
                null,
                new
                {
                    account.EmployeeId,
                    account.BankName,
                    account.BranchName,
                    AccountNumber =
                        SensitiveValueMasker.Mask(
                            account.AccountNumber),
                    IBAN =
                        SensitiveValueMasker.Mask(
                            account.IBAN),
                    account.IsPrimary,
                    account.IsActive
                });

            await transaction.CommitAsync(cancellationToken);

            var reloaded =
                await _context.EmployeeBankAccounts
                    .AsNoTracking()
                    .FirstAsync(
                        x => x.Id == account.Id,
                        cancellationToken);

            return Result<EmployeeBankAccountDto>.Succeeded(
                ToDto(reloaded));
        }
        catch (DbUpdateException exception)
            when (IsDuplicateKeyViolation(exception))
        {
            if (transaction.GetDbTransaction().Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return Result<EmployeeBankAccountDto>.Failure(
                "Another bank account is already the primary account for this employee.");
        }
        catch
        {
            if (transaction.GetDbTransaction().Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    public async Task<Result<EmployeeBankAccountDto>> UpdateAsync(
        int employeeId,
        int id,
        UpdateEmployeeBankAccountDto dto,
        CancellationToken cancellationToken = default)
    {
        var validation =
            await _updateValidator.ValidateAsync(
                dto,
                cancellationToken);

        if (!validation.IsValid)
        {
            return Result<EmployeeBankAccountDto>.Failure(
                string.Join(
                    Environment.NewLine,
                    validation.Errors.Select(x => x.ErrorMessage)));
        }

        if (!await EmployeeExistsAsync(employeeId, cancellationToken))
        {
            return Result<EmployeeBankAccountDto>.Failure(
                "Employee not found.");
        }

        var account =
            await FindAccountAsync(
                employeeId,
                id,
                cancellationToken);

        if (account is null)
        {
            return Result<EmployeeBankAccountDto>.Failure(
                "Bank account not found.");
        }

        // Update semantics (approved):
        // - account number: null/blank preserves, a real value replaces;
        // - IBAN: RemoveIban=true clears, a real value replaces,
        //   null/blank preserves.
        // Values that arrive already masked (containing '*') are treated
        // as "not supplied" so an older client that echoes a masked
        // response cannot overwrite the stored identifier.
        var requestedAccountNumber =
            ResolveUpdatedValue(dto.AccountNumber);

        var requestedIban =
            dto.RemoveIban
                ? null
                : ResolveUpdatedValue(dto.IBAN);

        var effectiveAccountNumber =
            string.IsNullOrWhiteSpace(requestedAccountNumber)
                ? account.AccountNumber
                : requestedAccountNumber.Trim();

        var effectiveIban =
            dto.RemoveIban
                ? null
                : string.IsNullOrWhiteSpace(requestedIban)
                    ? account.IBAN
                    : requestedIban.Trim();

        var duplicateMessage =
            await FindDuplicateMessageAsync(
                employeeId,
                excludeAccountId: id,
                dto.BankName,
                effectiveAccountNumber,
                effectiveIban,
                cancellationToken);

        if (duplicateMessage is not null)
        {
            return Result<EmployeeBankAccountDto>.Failure(
                duplicateMessage);
        }

        var oldValues =
            new
            {
                account.BankName,
                account.BranchName,
                AccountNumber =
                    SensitiveValueMasker.Mask(
                        account.AccountNumber),
                IBAN =
                    SensitiveValueMasker.Mask(
                        account.IBAN)
            };

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            account.BankName = dto.BankName.Trim();
            account.BranchName =
                string.IsNullOrWhiteSpace(dto.BranchName)
                    ? null
                    : dto.BranchName.Trim();
            account.AccountNumber = effectiveAccountNumber;
            account.IBAN = effectiveIban;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                "Update",
                "EmployeeBankAccount",
                account.Id.ToString(),
                oldValues,
                new
                {
                    account.BankName,
                    account.BranchName,
                    AccountNumber =
                        SensitiveValueMasker.Mask(
                            account.AccountNumber),
                    IBAN =
                        SensitiveValueMasker.Mask(
                            account.IBAN)
                });

            await transaction.CommitAsync(cancellationToken);

            var reloaded =
                await _context.EmployeeBankAccounts
                    .AsNoTracking()
                    .FirstAsync(
                        x => x.Id == id,
                        cancellationToken);

            return Result<EmployeeBankAccountDto>.Succeeded(
                ToDto(reloaded));
        }
        catch
        {
            if (transaction.GetDbTransaction().Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    public async Task<Result> DeleteAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default)
    {
        if (!await EmployeeExistsAsync(employeeId, cancellationToken))
        {
            return Result.Failure("Employee not found.");
        }

        var account =
            await FindAccountAsync(
                employeeId,
                id,
                cancellationToken);

        if (account is null)
        {
            return Result.Failure("Bank account not found.");
        }

        var oldValues =
            new
            {
                account.BankName,
                account.BranchName,
                AccountNumber =
                    SensitiveValueMasker.Mask(
                        account.AccountNumber),
                IBAN =
                    SensitiveValueMasker.Mask(
                        account.IBAN),
                account.IsPrimary,
                account.IsActive
            };

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            account.IsDeleted = true;
            account.IsActive = false;
            account.IsPrimary = false;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                "Delete",
                "EmployeeBankAccount",
                account.Id.ToString(),
                oldValues,
                new
                {
                    account.IsDeleted,
                    account.IsActive,
                    account.IsPrimary
                });

            await transaction.CommitAsync(cancellationToken);

            return Result.Succeeded("Bank account deleted.");
        }
        catch
        {
            if (transaction.GetDbTransaction().Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    public async Task<Result<EmployeeBankAccountDto>> SetPrimaryAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default)
    {
        if (!await EmployeeExistsAsync(employeeId, cancellationToken))
        {
            return Result<EmployeeBankAccountDto>.Failure(
                "Employee not found.");
        }

        var account =
            await FindAccountAsync(
                employeeId,
                id,
                cancellationToken);

        if (account is null)
        {
            return Result<EmployeeBankAccountDto>.Failure(
                "Bank account not found.");
        }

        if (!account.IsActive)
        {
            return Result<EmployeeBankAccountDto>.Failure(
                "An inactive bank account cannot be made primary.");
        }

        if (account.IsPrimary)
        {
            return Result<EmployeeBankAccountDto>.Succeeded(
                ToDto(account));
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var others =
                await _context.EmployeeBankAccounts
                    .Where(x =>
                        x.EmployeeId == employeeId &&
                        x.IsPrimary &&
                        x.Id != id)
                    .ToListAsync(cancellationToken);

            foreach (var other in others)
            {
                other.IsPrimary = false;
            }

            account.IsPrimary = true;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                "Update",
                "EmployeeBankAccount",
                account.Id.ToString(),
                new { account.EmployeeId, IsPrimary = false },
                new { account.EmployeeId, IsPrimary = true });

            await transaction.CommitAsync(cancellationToken);

            var reloaded =
                await _context.EmployeeBankAccounts
                    .AsNoTracking()
                    .FirstAsync(
                        x => x.Id == id,
                        cancellationToken);

            return Result<EmployeeBankAccountDto>.Succeeded(
                ToDto(reloaded));
        }
        catch (DbUpdateException exception)
            when (IsDuplicateKeyViolation(exception))
        {
            if (transaction.GetDbTransaction().Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return Result<EmployeeBankAccountDto>.Failure(
                "Another bank account is already the primary account for this employee.");
        }
        catch
        {
            if (transaction.GetDbTransaction().Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    public async Task<Result> ActivateAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default)
    {
        if (!await EmployeeExistsAsync(employeeId, cancellationToken))
        {
            return Result.Failure("Employee not found.");
        }

        var account =
            await FindAccountAsync(
                employeeId,
                id,
                cancellationToken);

        if (account is null)
        {
            return Result.Failure("Bank account not found.");
        }

        if (account.IsActive)
        {
            return Result.Succeeded("Bank account is already active.");
        }

        var wasPrimary = account.IsPrimary;

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            account.IsActive = true;

            if (account.IsPrimary)
            {
                account.IsPrimary = false;
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                "Activate",
                "EmployeeBankAccount",
                account.Id.ToString(),
                new { IsActive = false, IsPrimary = wasPrimary },
                new { account.IsActive, account.IsPrimary });

            await transaction.CommitAsync(cancellationToken);

            return Result.Succeeded("Bank account activated.");
        }
        catch
        {
            if (transaction.GetDbTransaction().Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    public async Task<Result> DeactivateAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken = default)
    {
        if (!await EmployeeExistsAsync(employeeId, cancellationToken))
        {
            return Result.Failure("Employee not found.");
        }

        var account =
            await FindAccountAsync(
                employeeId,
                id,
                cancellationToken);

        if (account is null)
        {
            return Result.Failure("Bank account not found.");
        }

        if (!account.IsActive && !account.IsPrimary)
        {
            return Result.Succeeded(
                "Bank account is already inactive.");
        }

        var wasPrimary = account.IsPrimary;

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            account.IsActive = false;
            account.IsPrimary = false;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                "Deactivate",
                "EmployeeBankAccount",
                account.Id.ToString(),
                new { IsActive = true, IsPrimary = wasPrimary },
                new { account.IsActive, account.IsPrimary });

            await transaction.CommitAsync(cancellationToken);

            return Result.Succeeded("Bank account deactivated.");
        }
        catch
        {
            if (transaction.GetDbTransaction().Connection is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    public async Task<Result<List<MyBankAccountDto>>> GetMyBankAccountsAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var employee =
            await _employeeQueries.GetByUserIdAsync(userId);

        if (employee is null)
        {
            return Result<List<MyBankAccountDto>>.Failure(
                "Employee profile not found.");
        }

        var accounts =
            await _context.EmployeeBankAccounts
                .AsNoTracking()
                .Where(x => x.EmployeeId == employee.Id)
                .OrderByDescending(x => x.IsPrimary)
                .ThenByDescending(x => x.IsActive)
                .ThenBy(x => x.Id)
                .ToListAsync(cancellationToken);

        return Result<List<MyBankAccountDto>>.Succeeded(
            accounts.Select(ToMaskedDto).ToList());
    }

    private async Task<bool> EmployeeExistsAsync(
        int employeeId,
        CancellationToken cancellationToken)
    {
        return await _context.Employees
            .AnyAsync(
                x => x.Id == employeeId,
                cancellationToken);
    }

    private async Task<EmployeeBankAccountEntity?> FindAccountAsync(
        int employeeId,
        int id,
        CancellationToken cancellationToken)
    {
        return await _context.EmployeeBankAccounts
            .FirstOrDefaultAsync(
                x => x.EmployeeId == employeeId && x.Id == id,
                cancellationToken);
    }

    private async Task<string?> FindDuplicateMessageAsync(
        int employeeId,
        int? excludeAccountId,
        string bankName,
        string accountNumber,
        string? iban,
        CancellationToken cancellationToken)
    {
        var normalizedIban = NormalizeIdentifier(iban);

        var others =
            await _context.EmployeeBankAccounts
                .Where(x =>
                    x.EmployeeId == employeeId &&
                    x.Id != excludeAccountId)
                .Select(x => new
                {
                    x.BankName,
                    x.AccountNumber,
                    x.IBAN
                })
                .ToListAsync(cancellationToken);

        foreach (var other in others)
        {
            if (normalizedIban.Length > 0)
            {
                if (NormalizeIdentifier(other.IBAN) == normalizedIban)
                {
                    return "This IBAN is already registered for this employee.";
                }
            }
            else if (
                NormalizeAccountNumber(other.AccountNumber) ==
                    NormalizeAccountNumber(accountNumber) &&
                NormalizeBankName(other.BankName) ==
                    NormalizeBankName(bankName))
            {
                return "This account number is already registered for this employee at the same bank.";
            }
        }

        return null;
    }

    private static string? ResolveUpdatedValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();

        // An already-masked value is not a real identifier. Never write it
        // back over the stored value.
        return trimmed.Contains('*')
            ? null
            : trimmed;
    }

    private static string NormalizeIdentifier(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : Regex.Replace(value, @"\s+", "").ToUpperInvariant();
    }

    private static string NormalizeAccountNumber(string? value)
    {
        return NormalizeIdentifier(value);
    }

    private static string NormalizeBankName(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : Regex.Replace(value.Trim(), @"\s+", " ")
                .ToUpperInvariant();
    }

    private static bool IsDuplicateKeyViolation(Exception exception)
    {
        for (Exception? current = exception;
             current is not null;
             current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                (sqlException.Number == UniqueIndexViolationNumber ||
                 sqlException.Number == UniqueConstraintViolationNumber))
            {
                return true;
            }
        }

        return false;
    }

    private static EmployeeBankAccountDto ToDto(
    EmployeeBankAccountEntity account)
    {
        return new EmployeeBankAccountDto
        {
            Id = account.Id,
            EmployeeId = account.EmployeeId,
            BankName = account.BankName,
            BranchName = account.BranchName,
            AccountNumber =
                SensitiveValueMasker.Mask(account.AccountNumber) ??
                string.Empty,
            IBAN = SensitiveValueMasker.Mask(account.IBAN),
            IsPrimary = account.IsPrimary,
            IsActive = account.IsActive,
            CreatedOn = account.CreatedOn,
            ModifiedOn = account.ModifiedOn
        };
    }

    private static MyBankAccountDto ToMaskedDto(
    EmployeeBankAccountEntity account)
    {
        return new MyBankAccountDto
        {
            Id = account.Id,
            BankName = account.BankName,
            BranchName = account.BranchName,
            MaskedAccountNumber =
                SensitiveValueMasker.Mask(account.AccountNumber) ??
                string.Empty,
            MaskedIban = SensitiveValueMasker.Mask(account.IBAN),
            IsPrimary = account.IsPrimary,
            IsActive = account.IsActive
        };
    }
}
