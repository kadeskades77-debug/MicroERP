namespace MicroERP.Application.Features.Payrolls.Reports.Validators
{
    using FluentValidation;
    using MicroERP.Application.Features.Payrolls.Reports.DTOs;

    public class BulkPayslipExportDtoValidator
        : AbstractValidator<BulkPayslipExportDto>
    {
        public BulkPayslipExportDtoValidator()
        {
            RuleFor(x => x.Ids)
                .Must(ids => ids is { Count: > 0 })
                .WithMessage("At least one payslip must be selected.");

            RuleFor(x => x.Ids)
                .Must(ids => ids == null ||
                    ids.Count <= BulkPayslipExportDto.MaxIds)
                .WithMessage(
                    "A maximum of " +
                    $"{BulkPayslipExportDto.MaxIds} " +
                    "payslips can be exported at once.");

            RuleFor(x => x.Ids)
                .Must(ids => ids == null ||
                    ids.Distinct().Count() == ids.Count)
                .WithMessage("Duplicate payslip IDs are not allowed.");

            RuleForEach(x => x.Ids)
                .GreaterThan(0)
                .WithMessage("Each payslip ID must be greater than zero.");
        }
    }
}
