namespace MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;

public class CreateEmployeeBankAccountDto
{
    public string BankName { get; set; } = null!;

    public string? BranchName { get; set; }

    public string AccountNumber { get; set; } = null!;

    public string? IBAN { get; set; }

    public bool IsPrimary { get; set; }
}
