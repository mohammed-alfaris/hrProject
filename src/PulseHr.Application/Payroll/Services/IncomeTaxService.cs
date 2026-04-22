namespace PulseHr.Application.Payroll.Services;

public record TaxBracketDto(decimal LowerBound, decimal? UpperBound, decimal Rate);

public class IncomeTaxService
{
    /// <summary>
    /// Calculates monthly income tax using progressive brackets.
    /// grossMonthly: monthly gross salary in JOD
    /// brackets: ordered list of annual tax brackets
    /// exemption: individual annual exemption (default 9,000 JOD)
    /// Returns monthly tax deduction rounded to 3 decimal places.
    /// </summary>
    public decimal CalculateMonthly(decimal grossMonthly, IEnumerable<TaxBracketDto> brackets, decimal exemption = 9000m)
    {
        var annualTaxable = Math.Max(0m, grossMonthly * 12 - exemption);
        if (annualTaxable == 0m) return 0m;

        decimal annualTax = 0m;

        foreach (var bracket in brackets.OrderBy(b => b.LowerBound))
        {
            if (annualTaxable <= bracket.LowerBound) break;

            var upper = bracket.UpperBound ?? annualTaxable;
            var inBracket = Math.Min(annualTaxable, upper) - bracket.LowerBound;
            if (inBracket > 0m)
                annualTax += inBracket * bracket.Rate;
        }

        return Math.Round(annualTax / 12m, 3, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Simulates tax using Jordan 2024 default brackets (for preview only — production uses DB brackets).
    /// </summary>
    public decimal SimulateDefault(decimal grossMonthly)
    {
        var brackets = new[]
        {
            new TaxBracketDto(0m,     5000m,  0.05m),
            new TaxBracketDto(5000m,  10000m, 0.10m),
            new TaxBracketDto(10000m, 15000m, 0.15m),
            new TaxBracketDto(15000m, 20000m, 0.20m),
            new TaxBracketDto(20000m, null,   0.25m)
        };
        return CalculateMonthly(grossMonthly, brackets);
    }
}
