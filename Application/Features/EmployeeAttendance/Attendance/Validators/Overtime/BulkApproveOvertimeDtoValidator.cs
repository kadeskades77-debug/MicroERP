using FluentValidation;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.DTOs.Overtime;

namespace MicroERP.Application.Features.EmployeeAttendance.Attendance.Validators.Overtime;

public class BulkApproveOvertimeDtoValidator
    : AbstractValidator<BulkApproveOvertimeDto>
{
    public const int MaxIds = 5000;

    public BulkApproveOvertimeDtoValidator()
    {
        RuleFor(x => x)
            .Must(x =>
                HasIds(x) != HasSelectionToken(x))
            .WithMessage(
                "Provide either overtime request IDs or a selection token, not both.");

        When(x => HasIds(x), () =>
        {
            RuleFor(x => x.Ids!)
                .Must(ids => ids.Count <= MaxIds)
                .WithMessage(
                    $"No more than {MaxIds} overtime requests can be approved at once.");

            RuleFor(x => x.Ids!)
                .Must(ids => ids.Distinct().Count() == ids.Count)
                .WithMessage(
                    "Overtime request IDs must be distinct.");

            RuleForEach(x => x.Ids)
                .GreaterThan(0)
                .WithMessage("Invalid overtime request ID.");
        });

        When(x => HasSelectionToken(x), () =>
        {
            RuleFor(x => x.SelectionToken!)
                .Matches("^[a-fA-F0-9]{32}$")
                .WithMessage("Invalid or expired overtime selection token.");

            RuleFor(x => x.ExcludedIds!)
                .Must(ids => ids == null || ids.Count <= MaxIds)
                .WithMessage(
                    $"No more than {MaxIds} exclusions can be supplied.")
                .Must(ids =>
                    ids == null ||
                    ids.Distinct().Count() == ids.Count)
                .WithMessage(
                    "Excluded overtime request IDs must be distinct.");

            RuleForEach(x => x.ExcludedIds)
                .GreaterThan(0)
                .WithMessage("Invalid excluded overtime request ID.");
        });

        When(x => !HasSelectionToken(x), () =>
        {
            RuleFor(x => x.ExcludedIds)
                .Must(ids => ids == null || ids.Count == 0)
                .WithMessage(
                    "Exclusions are only valid with a selection token.");
        });
    }

    private static bool HasIds(BulkApproveOvertimeDto dto)
        => dto.Ids is { Count: > 0 };

    private static bool HasSelectionToken(BulkApproveOvertimeDto dto)
        => !string.IsNullOrWhiteSpace(dto.SelectionToken);
}
