namespace PulseHr.Application.Leaves.Services;

public class LeaveBalanceService
{
    /// <summary>
    /// Returns entitled annual leave days per Jordan Labour Law:
    /// - 14 days for employees with less than 5 completed years
    /// - 21 days for employees with 5 or more completed years
    /// </summary>
    public int GetAnnualEntitlement(DateOnly hireDate, int forYear)
    {
        var yearsOfService = forYear - hireDate.Year;
        if (hireDate.Month > 1 || (hireDate.Month == 1 && hireDate.Day > 1))
            yearsOfService = forYear - hireDate.Year - 1;

        // Adjust: if anniversary falls in forYear, count completed years as of Dec 31
        var anniversary = hireDate.AddYears(forYear - hireDate.Year);
        if (anniversary.Year <= forYear)
            yearsOfService = forYear - hireDate.Year;

        return yearsOfService >= 5 ? 21 : 14;
    }

    /// <summary>
    /// Returns sick leave daily pay factor for a given day number within the sick leave period.
    /// Days 1–14: full pay (1.0), days 15–28: half pay (0.5), beyond: unpaid (0.0)
    /// </summary>
    public decimal GetSickPayFactor(int dayNumber)
    {
        if (dayNumber <= 14) return 1.0m;
        if (dayNumber <= 28) return 0.5m;
        return 0.0m;
    }

    /// <summary>
    /// Calculates end-of-service gratuity for non-SSC-exempt employees (Jordan Labour Law Art. 32).
    /// Formula: (last basic salary / 30) × completed years × 30 days
    /// </summary>
    public decimal CalculateEosGratuity(decimal lastBasicSalary, DateOnly hireDate, DateOnly terminationDate)
    {
        var completedYears = terminationDate.Year - hireDate.Year;
        if (terminationDate < hireDate.AddYears(completedYears))
            completedYears--;

        if (completedYears <= 0) return 0m;

        var dailyRate = lastBasicSalary / 30m;
        return Math.Round(dailyRate * completedYears * 30m, 3, MidpointRounding.AwayFromZero);
    }
}
