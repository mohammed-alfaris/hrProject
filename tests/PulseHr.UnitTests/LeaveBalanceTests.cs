using PulseHr.Application.Leaves.Services;

namespace PulseHr.UnitTests;

public class LeaveBalanceTests
{
    private readonly LeaveBalanceService _svc = new();

    [Fact]
    public void LessThan5Years_14DaysEntitlement()
    {
        var hireDate = new DateOnly(2020, 6, 1);
        Assert.Equal(14, _svc.GetAnnualEntitlement(hireDate, 2024)); // 4.x years
    }

    [Fact]
    public void Exactly5Years_21DaysEntitlement()
    {
        var hireDate = new DateOnly(2019, 1, 1);
        Assert.Equal(21, _svc.GetAnnualEntitlement(hireDate, 2024)); // exactly 5 years
    }

    [Fact]
    public void MoreThan5Years_21DaysEntitlement()
    {
        var hireDate = new DateOnly(2015, 3, 15);
        Assert.Equal(21, _svc.GetAnnualEntitlement(hireDate, 2024)); // 9 years
    }

    [Fact]
    public void SickLeave_Days1to14_FullPay()
    {
        Assert.Equal(1.0m, _svc.GetSickPayFactor(1));
        Assert.Equal(1.0m, _svc.GetSickPayFactor(14));
    }

    [Fact]
    public void SickLeave_Days15to28_HalfPay()
    {
        Assert.Equal(0.5m, _svc.GetSickPayFactor(15));
        Assert.Equal(0.5m, _svc.GetSickPayFactor(28));
    }

    [Fact]
    public void SickLeave_Beyond28_NoPay()
    {
        Assert.Equal(0.0m, _svc.GetSickPayFactor(29));
        Assert.Equal(0.0m, _svc.GetSickPayFactor(60));
    }

    [Fact]
    public void EosGratuity_5Years_Correct()
    {
        // Basic 1000 JOD, 5 years: (1000/30) × 5 × 30 = 5000 JOD
        var gratuity = _svc.CalculateEosGratuity(1000m, new DateOnly(2019, 1, 1), new DateOnly(2024, 1, 1));
        Assert.Equal(5000m, gratuity);
    }

    [Fact]
    public void EosGratuity_LessThanOneYear_Zero()
    {
        var gratuity = _svc.CalculateEosGratuity(1000m, new DateOnly(2024, 1, 1), new DateOnly(2024, 6, 1));
        Assert.Equal(0m, gratuity);
    }
}
