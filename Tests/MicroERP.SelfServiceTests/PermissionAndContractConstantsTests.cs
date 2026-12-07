using MicroERP.Application.Authorization.Permissions;
using MicroERP.Application.Features.Payrolls.DTOs;
using Xunit;

namespace MicroERP.SelfServiceTests;

public sealed class PermissionAndContractConstantsTests
{
    [Fact]
    public void HrPayrollViewPermission_IsUnchanged()
    {
        Assert.Equal("HR.Payroll.View", HRPermissions.Payroll.View);
    }

    [Fact]
    public void SelfServicePayslipPermission_HasExpectedKey()
    {
        Assert.Equal("Payroll.MyPayslip", EmployeePermissions.Payslip.My);
    }

    [Fact]
    public void SelfServicePermissionKey_IsNotTheHrPermissionKey()
    {
        Assert.NotEqual(HRPermissions.Payroll.View, EmployeePermissions.Payslip.My);
    }

    [Fact]
    public void MyPayslipListItemDto_ExposesNoBankFields()
    {
        var bankProperties = typeof(MyPayslipListItemDto)
            .GetProperties()
            .Where(p =>
                p.Name.Contains("Bank", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Contains("Iban", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Contains("Account", StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Name)
            .ToArray();

        Assert.Empty(bankProperties);
    }
}
