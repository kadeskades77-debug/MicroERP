namespace MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;

public class MyBankAccountDto
{
    public int Id { get; set; }

    public string BankName { get; set; } = null!;

    public string? BranchName { get; set; }

    public string MaskedAccountNumber { get; set; } = null!;

    public string? MaskedIban { get; set; }

    public bool IsPrimary { get; set; }

    public bool IsActive { get; set; }
}
