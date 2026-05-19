namespace PulseHr.Application.Payroll.Services;

public record SscResult(
    decimal SscBase,
    decimal EmployeeShare,
    decimal EmployerShare,
    bool CapApplied
);

public class SscCalculationService
{
    public SscResult Calculate(decimal grossMonthly, decimal employeeRate, decimal employerRate, decimal monthlyCap)
    {
        var capApplied = grossMonthly > monthlyCap;
        var sscBase = capApplied ? monthlyCap : grossMonthly;
        var employeeShare = Math.Round(sscBase * employeeRate, 3, MidpointRounding.AwayFromZero);
        var employerShare = Math.Round(sscBase * employerRate, 3, MidpointRounding.AwayFromZero);
        return new SscResult(sscBase, employeeShare, employerShare, capApplied);
    }

    public SscResult CalculateDefault(decimal grossMonthly)
        => Calculate(grossMonthly, 0.075m, 0.1425m, 3500m);

    public SscResult CalculateProrated(decimal declaredSalary, decimal employeeRate, decimal employerRate,
        decimal monthlyCap, int workedDays, int totalDays)
    {
        var capApplied = declaredSalary > monthlyCap;
        var sscBase = capApplied ? monthlyCap : declaredSalary;
        if (workedDays < totalDays)
            sscBase = Math.Round(sscBase * workedDays / totalDays, 3, MidpointRounding.AwayFromZero);
        var employeeShare = Math.Round(sscBase * employeeRate, 3, MidpointRounding.AwayFromZero);
        var employerShare = Math.Round(sscBase * employerRate, 3, MidpointRounding.AwayFromZero);
        return new SscResult(sscBase, employeeShare, employerShare, capApplied);
    }
}
