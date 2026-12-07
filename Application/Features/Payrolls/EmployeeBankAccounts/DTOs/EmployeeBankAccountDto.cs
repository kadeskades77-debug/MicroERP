namespace MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;

public class EmployeeBankAccountDto
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    public string BankName { get; set; } = null!;

    public string? BranchName { get; set; }

    public string AccountNumber { get; set; } = null!;

    public string? IBAN { get; set; }

    public bool IsPrimary { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedOn { get; set; }

    public DateTime? ModifiedOn { get; set; }
}
