using FluentValidation;
using MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.DTOs;

namespace MicroERP.Application.Features.Payrolls.EmployeeBankAccounts.Validators;

public class UpdateEmployeeBankAccountValidator
    : AbstractValidator<UpdateEmployeeBankAccountDto>
{
    public UpdateEmployeeBankAccountValidator()
    {
        RuleFor(x => x.BankName)
            .NotEmpty()
            .WithMessage("Bank name is required.")
            .MaximumLength(100)
            .WithMessage("Bank name cannot exceed 100 characters.");

        RuleFor(x => x.BranchName)
            .MaximumLength(100)
            .WithMessage("Branch name cannot exceed 100 characters.");

        // Blank/null means "preserve the existing account number", so it
        // is not required on update. Create-time validation still requires
        // it (see CreateEmployeeBankAccountValidator).
        RuleFor(x => x.AccountNumber)
            .MaximumLength(50)
            .WithMessage("Account number cannot exceed 50 characters.");

        RuleFor(x => x.IBAN)
            .MaximumLength(50)
            .WithMessage("IBAN cannot exceed 50 characters.");
    }
}
