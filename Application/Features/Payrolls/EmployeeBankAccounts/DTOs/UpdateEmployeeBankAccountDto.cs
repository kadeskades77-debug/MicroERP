namespace MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;

public class UpdateEmployeeBankAccountDto
{
    public string BankName { get; set; } = null!;

    public string? BranchName { get; set; }

    // Null/blank means "keep the existing account number". A non-empty
    // value replaces it.
    public string? AccountNumber { get; set; }

    // Null/blank means "keep the existing IBAN" unless RemoveIban is
    // true. A non-empty value replaces it.
    public string? IBAN { get; set; }

    // Explicitly clears the stored IBAN when true.
    public bool RemoveIban { get; set; }
}
