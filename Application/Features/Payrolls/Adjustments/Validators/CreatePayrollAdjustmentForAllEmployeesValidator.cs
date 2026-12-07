using FluentValidation;
using MicroERP.Application.Features.Payrolls.Adjustments.DTOs;
using MicroERP.Domin.Enums;

namespace MicroERP.Application.Features.Payrolls.Adjustments.Validators;

public class CreatePayrollAdjustmentForAllEmployeesValidator
    : AbstractValidator<CreatePayrollAdjustmentForAllEmployeesDto>
{
    public CreatePayrollAdjustmentForAllEmployeesValidator()
    {
        RuleFor(x => x.TargetingMode)
            .IsInEnum()
            .WithMessage("Invalid or missing targeting mode.");


        RuleFor(x => x.Type)
            .IsInEnum()
            .WithMessage("Invalid adjustment type.");


        RuleFor(x => x.Title)
            .NotEmpty()
            .WithMessage("Title is required.")

            .MaximumLength(200)
            .WithMessage("Title maximum length is 200 characters.");


        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .WithMessage("Amount must be greater than zero.");


        When(
            x => x.TargetingMode ==
                PayrollAdjustmentTargetingMode.AllActiveEmployees,
            () =>
            {
                RuleFor(x => x.EmployeeIds)
                    .Empty()
                    .WithMessage(
                        "EmployeeIds must not be supplied when targeting all active employees.");
            });


        When(
            x => x.TargetingMode ==
                PayrollAdjustmentTargetingMode.SelectedEmployees,
            () =>
            {
                RuleFor(x => x.EmployeeIds)
                    .NotEmpty()
                    .WithMessage(
                        "EmployeeIds are required when targeting selected employees.");


                RuleFor(x => x.EmployeeIds!)
                    .Must(ids => ids.All(id => id > 0))
                    .WithMessage(
                        "Employee ids must be greater than zero.")
                    .When(x => x.EmployeeIds != null);
            });
    }
}
