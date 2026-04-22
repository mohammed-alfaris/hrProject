using PulseHr.Application.Payroll.Services;

namespace PulseHr.UnitTests;

public class IncomeTaxTests
{
    private readonly IncomeTaxService _svc = new();

    private static readonly TaxBracketDto[] DefaultBrackets =
    [
        new(0m,     5000m,  0.05m),
        new(5000m,  10000m, 0.10m),
        new(10000m, 15000m, 0.15m),
        new(15000m, 20000m, 0.20m),
        new(20000m, null,   0.25m)
    ];

    [Fact]
    public void BelowExemption_NoTax()
    {
        // 9000 JOD / 12 = 750 JOD/month → annual = 9000, taxable = 0
        var tax = _svc.CalculateMonthly(750m, DefaultBrackets, 9000m);
        Assert.Equal(0m, tax);
    }

    [Fact]
    public void ExactlyExemption_NoTax()
    {
        var tax = _svc.CalculateMonthly(750m, DefaultBrackets);
        Assert.Equal(0m, tax);
    }

    [Fact]
    public void SlightlyAboveExemption_TaxOnDifference()
    {
        // Annual = 12,000 → taxable = 3,000 → all in 5% bracket → annual tax = 150 → monthly = 12.500
        var tax = _svc.CalculateMonthly(1000m, DefaultBrackets);
        Assert.Equal(12.500m, tax);
    }

    [Fact]
    public void SpansTwoBrackets()
    {
        // Annual = 18,000 → taxable = 9,000
        // 5,000 × 5% = 250 + 4,000 × 10% = 400 → total = 650 → monthly = 54.167
        var tax = _svc.CalculateMonthly(1500m, DefaultBrackets);
        Assert.Equal(54.167m, tax);
    }

    [Fact]
    public void HighIncome_UsesTopBracket()
    {
        // Annual = 36,000 → taxable = 27,000
        // 5k×5% + 5k×10% + 5k×15% + 5k×20% + 7k×25% = 250+500+750+1000+1750 = 4250 → monthly = 354.167
        var tax = _svc.CalculateMonthly(3000m, DefaultBrackets);
        Assert.Equal(354.167m, tax);
    }

    [Fact]
    public void SimulateDefault_MatchesManual()
    {
        var viaSim = _svc.SimulateDefault(1000m);
        var viaCalc = _svc.CalculateMonthly(1000m, DefaultBrackets);
        Assert.Equal(viaCalc, viaSim);
    }
}
