using PulseHr.Application.Payroll.Services;

namespace PulseHr.UnitTests;

public class SscCalculationTests
{
    private readonly SscCalculationService _svc = new();

    [Fact]
    public void BelowCap_NoCapApplied()
    {
        var result = _svc.CalculateDefault(3400m);

        Assert.False(result.CapApplied);
        Assert.Equal(3400m, result.SscBase);
        Assert.Equal(255m, result.EmployeeShare);       // 3400 × 0.075
        Assert.Equal(484.500m, result.EmployerShare);   // 3400 × 0.1425
    }

    [Fact]
    public void ExactlyCap_NoCapApplied()
    {
        var result = _svc.CalculateDefault(3500m);

        Assert.False(result.CapApplied);
        Assert.Equal(3500m, result.SscBase);
        Assert.Equal(262.500m, result.EmployeeShare);   // 3500 × 0.075
        Assert.Equal(498.750m, result.EmployerShare);   // 3500 × 0.1425
    }

    [Fact]
    public void AboveCap_CapApplied_MaxAt3500()
    {
        var result = _svc.CalculateDefault(4000m);

        Assert.True(result.CapApplied);
        Assert.Equal(3500m, result.SscBase);
        Assert.Equal(262.500m, result.EmployeeShare);   // same as cap
        Assert.Equal(498.750m, result.EmployerShare);
    }

    [Fact]
    public void Zero_ReturnsZero()
    {
        var result = _svc.CalculateDefault(0m);
        Assert.Equal(0m, result.EmployeeShare);
        Assert.Equal(0m, result.EmployerShare);
        Assert.False(result.CapApplied);
    }

    [Fact]
    public void CustomRates_Correct()
    {
        var result = _svc.Calculate(2000m, 0.08m, 0.15m, 2500m);
        Assert.Equal(160m, result.EmployeeShare);  // 2000 × 0.08
        Assert.Equal(300m, result.EmployerShare);  // 2000 × 0.15
    }
}
