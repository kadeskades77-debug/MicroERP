using FluentValidation;
using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;

namespace MicroERP.Application.Features.Payrolls.EmployeeLoans.Validators;

public class CreateEmployeeLoanValidator : AbstractValidator<CreateEmployeeLoanDto>
{
    public CreateEmployeeLoanValidator()
    {
        RuleFor(x => x.EmployeeId)
            .GreaterThan(0)
            .WithMessage("Employee is required.");

        // Title may be null, empty, or whitespace-only.
        // EmployeeLoanService.CreateAsync applies the default
        // "Employee Loan" before persistence, so validation must not
        // reject a missing Title. The 200-character limit still applies
        // to any user-supplied value.
        RuleFor(x => x.Title)
            .MaximumLength(200);

        RuleFor(x => x.TotalAmount)
            .GreaterThan(0)
            .WithMessage("Total amount must be greater than zero.");

        RuleFor(x => x.InstallmentAmount)
            .GreaterThan(0)
            .WithMessage("Installment amount must be greater than zero.");


        RuleFor(x => x)
            .Must(x => x.InstallmentAmount <= x.TotalAmount)
            .WithMessage("Installment amount cannot be greater than total loan amount.");

        RuleFor(x => x.StartDate)
            .Must(x => IsWithinStartWindow(x))
            .WithMessage(
                "Start date must be between the first day of the current month and today.");

        RuleFor(x => x.Notes)
            .MaximumLength(1000);
    }

    private static bool IsWithinStartWindow(DateOnly startDate)
    {
        var today =
            DateOnly.FromDateTime(DateTime.Today);

        var firstDayOfCurrentMonth =
            new DateOnly(today.Year, today.Month, 1);

        return startDate >= firstDayOfCurrentMonth &&
               startDate <= today;
    }
}
