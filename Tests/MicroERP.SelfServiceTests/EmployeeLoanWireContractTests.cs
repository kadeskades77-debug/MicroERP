using MicroERP.Application.Features.Payrolls.EmployeeLoans.DTOs;
using Xunit;

namespace MicroERP.SelfServiceTests;

// Wire-contract pins: the backend DTO shapes are the source of truth the
// frontend types must mirror (F-009, F-023, F-024). Reflection only, so
// these facts need no database; they join the loan collection anyway so
// they are never scheduled alongside a mutating loan test.
[Collection("EmployeeLoanCreateTests")]
public sealed class EmployeeLoanWireContractTests
{
    // =========================================================
    // F-009 - Update contract stays {Title?, Notes?}
    // =========================================================

    [Fact]
    public void UpdateDto_ExposesOnlyTitleAndNotes()
    {
        var propertyNames = typeof(UpdateEmployeeLoanDto)
            .GetProperties()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Equal(2, propertyNames.Count);
        Assert.Contains("Title", propertyNames);
        Assert.Contains("Notes", propertyNames);
    }


    // =========================================================
    // F-023 - Installment wire keeps employeeLoanId / skippedAt
    // =========================================================

    [Fact]
    public void InstallmentDto_ExposesWireFieldNames()
    {
        var propertyNames = typeof(EmployeeLoanInstallmentDto)
            .GetProperties()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("EmployeeLoanId", propertyNames);
        Assert.Contains("SkippedAt", propertyNames);
        Assert.DoesNotContain("LoanId", propertyNames);
        Assert.DoesNotContain("IsSkipped", propertyNames);
    }


    // =========================================================
    // F-024 - Loan wire never declares createdAt / updatedAt
    // =========================================================

    [Fact]
    public void LoanDto_DoesNotExposeCreatedAtOrUpdatedAt()
    {
        var propertyNames = typeof(EmployeeLoanDto)
            .GetProperties()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain("CreatedAt", propertyNames);
        Assert.DoesNotContain("UpdatedAt", propertyNames);
        Assert.Contains("EmployeeId", propertyNames);
        Assert.Contains("StartDate", propertyNames);
    }
}
