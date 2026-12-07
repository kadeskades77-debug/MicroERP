using MicroERP.Application.Features.Leaves.LeaveCarryForwards.DTOs;
using MicroERP.Application.Features.Leaves.LeaveCarryForwards.Validators;
using Xunit;

namespace MicroERP.CarryForwardTests;

public sealed class CarryForwardValidatorTests
{
    // =========================================================
    // ApproveCarryForwardDtoValidator
    // =========================================================

    [Fact]
    public void Approve_Allows_NullApprovedDays()
    {
        var validator = new ApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new ApproveCarryForwardDto { ApprovedDays = null });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Approve_Allows_PositiveApprovedDays()
    {
        var validator = new ApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new ApproveCarryForwardDto { ApprovedDays = 5 });

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Approve_Rejects_ZeroApprovedDays()
    {
        var validator = new ApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new ApproveCarryForwardDto { ApprovedDays = 0 });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Approved days must be greater than zero",
            result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Approve_Rejects_NegativeApprovedDays()
    {
        var validator = new ApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new ApproveCarryForwardDto { ApprovedDays = -3 });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Approved days must be greater than zero",
            result.Errors[0].ErrorMessage);
    }


    // =========================================================
    // BulkApproveCarryForwardDtoValidator
    // =========================================================

    [Fact]
    public void Bulk_Rejects_NullItems()
    {
        var validator = new BulkApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new BulkApproveCarryForwardDto { Items = null! });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Carry-forward items are required",
            result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Bulk_Rejects_EmptyItems()
    {
        var validator = new BulkApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new BulkApproveCarryForwardDto
            {
                Items = Array.Empty<ApproveCarryForwardItemDto>()
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Carry-forward items are required",
            result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Bulk_Rejects_ItemWithInvalidId()
    {
        var validator = new BulkApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new BulkApproveCarryForwardDto
            {
                Items = new[]
                {
                    new ApproveCarryForwardItemDto { Id = 0 }
                }
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Carry-forward id is required",
            result.Errors.Select(x => x.ErrorMessage));
    }

    [Fact]
    public void Bulk_Rejects_ItemWithZeroApprovedDays()
    {
        var validator = new BulkApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new BulkApproveCarryForwardDto
            {
                Items = new[]
                {
                    new ApproveCarryForwardItemDto
                    {
                        Id = 1,
                        ApprovedDays = 0
                    }
                }
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Approved days must be greater than zero",
            result.Errors.Select(x => x.ErrorMessage));
    }

    [Fact]
    public void Bulk_Rejects_ItemWithNegativeApprovedDays()
    {
        var validator = new BulkApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new BulkApproveCarryForwardDto
            {
                Items = new[]
                {
                    new ApproveCarryForwardItemDto
                    {
                        Id = 1,
                        ApprovedDays = -1
                    }
                }
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Approved days must be greater than zero",
            result.Errors.Select(x => x.ErrorMessage));
    }

    [Fact]
    public void Bulk_Allows_ValidItems()
    {
        var validator = new BulkApproveCarryForwardDtoValidator();

        var result = validator.Validate(
            new BulkApproveCarryForwardDto
            {
                Items = new[]
                {
                    new ApproveCarryForwardItemDto
                    {
                        Id = 1,
                        ApprovedDays = 5
                    },
                    new ApproveCarryForwardItemDto { Id = 2 }
                }
            });

        Assert.True(result.IsValid);
    }


    // =========================================================
    // RejectCarryForwardDtoValidator
    // =========================================================

    [Fact]
    public void Reject_Rejects_NullReason()
    {
        var validator = new RejectCarryForwardDtoValidator();

        var result = validator.Validate(
            new RejectCarryForwardDto { RejectionReason = null! });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Rejection reason is required",
            result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Reject_Rejects_EmptyReason()
    {
        var validator = new RejectCarryForwardDtoValidator();

        var result = validator.Validate(
            new RejectCarryForwardDto { RejectionReason = "" });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Rejection reason is required",
            result.Errors[0].ErrorMessage);
    }

    [Fact]
    public void Reject_Rejects_ReasonOver500Characters()
    {
        var validator = new RejectCarryForwardDtoValidator();

        var result = validator.Validate(
            new RejectCarryForwardDto
            {
                RejectionReason = new string('x', 501)
            });

        Assert.False(result.IsValid);
        Assert.Contains(
            "Rejection reason cannot exceed 500 characters",
            result.Errors.Select(x => x.ErrorMessage));
    }

    [Fact]
    public void Reject_Allows_ReasonExactly500Characters()
    {
        var validator = new RejectCarryForwardDtoValidator();

        var result = validator.Validate(
            new RejectCarryForwardDto
            {
                RejectionReason = new string('x', 500)
            });

        Assert.True(result.IsValid);
    }
}
